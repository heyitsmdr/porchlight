using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using Random = UnityEngine.Random;

namespace Porchlight.Client.Animation
{
    /// <summary>
    /// Animates a character model with the clips exported in
    /// <c>Character.fbx</c>, in two layers:
    /// <list type="bullet">
    /// <item>Locomotion, always running: Idle blending into Walk by how fast
    /// the character moves. It watches its own transform, so it works the
    /// same for the local player, moved by input, and for neighbours, moved
    /// by server updates. Walk plays faster or slower to match the speed,
    /// so feet don't slide.</item>
    /// <item>Actions (<see cref="CharacterAction"/>), one at a time, played
    /// over the whole body with <see cref="Play"/> and blended in and out.
    /// A new action crossfades from the one before, which keeps playing
    /// while it fades, so a restarted jump doesn't pop. An action with
    /// moving versions blends between its standing and moving clip by the
    /// same walking weight as the locomotion layer.</item>
    /// </list>
    /// Built on the Playables API rather than an Animator Controller asset,
    /// so new clips and actions are added in code without the Editor. Does
    /// nothing on a model without the clips (the capsule fallback).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CharacterAnimator : MonoBehaviour
    {
        const string ModelPath = "Models/Character";

        // How far the Walk clip carries the character per second at its own
        // pace: WALK_STRIDE over WALK_FRAMES at 60 fps in character.py.
        const float WalkClipSpeed = 4f;
        // Speed (m/s) at which walking has fully replaced standing.
        const float WalkFullSpeed = 1.2f;
        // Limits on how much Walk is sped up or slowed down. The top one
        // keeps up with running (7 m/s, Shift in PlayerMover) without sliding.
        const float MinWalkRate = 0.6f, MaxWalkRate = 1.8f;
        // How quickly the measured speed follows the real one.
        const float SpeedSharpness = 12f;
        // Faster than this in one frame is a teleport (a snap-back or a respawn), not a walk.
        const float TeleportSpeed = 15f;

        static Dictionary<string, AnimationClip> clips;

        /// <summary>Raised when an action starts playing (see <see cref="Play"/>).</summary>
        public event Action<CharacterAction> ActionStarted;

        PlayableGraph graph;
        AnimationLayerMixerPlayable layers;   // 0 locomotion, 1 actions
        AnimationMixerPlayable locomotion;    // 0 idle, 1 walk
        AnimationMixerPlayable actions;       // two slots: the current action and the one it replaced
        AnimationClipPlayable idle, walk;

        // An action playing in one of the two slots.
        struct Slot
        {
            public CharacterAction Action;
            public Playable Playable;           // the clip, or a mixer of its standing (0) and moving (1) clips
            public bool Moving;                 // whether Playable is that mixer
            public float Time, Length;
            public float Fade;      // the replaced action's weight as it fades out

            public bool Active => Action != null;

            // How strongly the action shows over locomotion, from its own fade in and out.
            public float Envelope()
            {
                var fadeIn = Action.FadeIn > 0f ? Mathf.Clamp01(Time / Action.FadeIn) : 1f;
                var fadeOut = Action.FadeOut > 0f ? Mathf.Clamp01((Length - Time) / Action.FadeOut) : 1f;
                return Mathf.Min(fadeIn, fadeOut);
            }
        }

        readonly Slot[] slots = new Slot[2];
        readonly float[] weights = new float[2];
        int current;            // index of the current action's slot
        float crossfade;        // seconds over which the replaced action fades out
        float idleTime, walkTime;
        CharacterAction lastAction;
        int variant;            // the clip variant lastAction played
        float speed;
        float walking;          // 0 standing to 1 walking, as the locomotion layer shows it
        Vector3 lastPosition;

        /// <summary>The speed the locomotion layer is showing, in m/s.</summary>
        public float Speed => speed;

        /// <summary>The action playing now, or null.</summary>
        public CharacterAction Current => slots[current].Action;

        /// <summary>
        /// Adds an animator to a character model, or returns null if the
        /// model has no rig or the clips aren't built.
        /// </summary>
        public static CharacterAnimator Attach(GameObject model)
        {
            if (Clip("Idle") == null || Clip("Walk") == null) return null;
            if (model.GetComponentInChildren<SkinnedMeshRenderer>(true) == null) return null;
            return model.AddComponent<CharacterAnimator>();
        }

        /// <summary>
        /// Plays an action over the whole body, crossfading from any action
        /// already playing. Returns false, and does nothing, if its clip is
        /// missing, or it is already playing and not yet past its
        /// <see cref="CharacterAction.RestartAfter"/>.
        /// </summary>
        public bool Play(CharacterAction next)
        {
            if (next == null || next.Clips.Count == 0 || !graph.IsValid()) return false;
            var playing = slots[current];
            if (playing.Action == next && playing.Time < next.RestartAfter) return false;

            // Pick a variant, never the same one twice running (two variants alternate).
            var pick = next.Clips.Count == 1 ? 0 : Random.Range(0, next.Clips.Count - 1);
            if (next.Clips.Count > 1 && lastAction == next && pick >= variant) pick++;
            var clip = Clip(next.Clips[pick]);
            if (clip == null) return false;
            var moving = next.MovingClips != null && pick < next.MovingClips.Count ? Clip(next.MovingClips[pick]) : null;
            variant = pick;
            lastAction = next;

            // The current action moves to the other slot's place and fades out there.
            var other = 1 - current;
            Clear(other);
            if (playing.Active)
            {
                playing.Fade = playing.Envelope();
                slots[current] = playing;
                crossfade = Mathf.Max(next.FadeIn, 0.05f);
                current = other;
                other = 1 - current;
            }

            Playable playable = ClipPlayable(clip);
            if (moving != null)
            {
                var mixer = AnimationMixerPlayable.Create(graph, 2);
                graph.Connect(playable, 0, mixer, 0);
                graph.Connect(ClipPlayable(moving), 0, mixer, 1);
                SetMoving(mixer);
                playable = mixer;
            }
            graph.Connect(playable, 0, actions, current);
            slots[current] = new Slot { Action = next, Playable = playable, Moving = moving != null, Length = clip.length };
            ActionStarted?.Invoke(next);
            return true;
        }

        /// <summary>Stops the current action, blending back to locomotion over its fade-out.</summary>
        public void Stop()
        {
            ref var s = ref slots[current];
            if (s.Active) s.Time = Mathf.Max(s.Time, s.Length - s.Action.FadeOut);
        }

        AnimationClipPlayable ClipPlayable(AnimationClip clip)
        {
            var playable = AnimationClipPlayable.Create(graph, clip);
            playable.SetApplyFootIK(false);
            return playable;
        }

        // Shares a standing/moving mixer between its two clips by the walking weight.
        void SetMoving(Playable mixer)
        {
            mixer.SetInputWeight(0, 1f - walking);
            mixer.SetInputWeight(1, walking);
        }

        void Clear(int index)
        {
            ref var s = ref slots[index];
            if (s.Playable.IsValid())
            {
                actions.DisconnectInput(index);
                graph.DestroySubgraph(s.Playable);
            }
            actions.SetInputWeight(index, 0f);
            s = default;
        }

        void Awake()
        {
            var animator = GetComponent<Animator>();
            if (animator == null) animator = gameObject.AddComponent<Animator>();
            animator.applyRootMotion = false;

            graph = PlayableGraph.Create($"{name} animation");
            graph.SetTimeUpdateMode(DirectorUpdateMode.Manual); // times are set by hand in LateUpdate
            idle = AnimationClipPlayable.Create(graph, Clip("Idle"));
            walk = AnimationClipPlayable.Create(graph, Clip("Walk"));
            locomotion = AnimationMixerPlayable.Create(graph, 2);
            graph.Connect(idle, 0, locomotion, 0);
            graph.Connect(walk, 0, locomotion, 1);
            actions = AnimationMixerPlayable.Create(graph, 2);
            layers = AnimationLayerMixerPlayable.Create(graph, 2);
            graph.Connect(locomotion, 0, layers, 0);
            graph.Connect(actions, 0, layers, 1);
            layers.SetInputWeight(0, 1f);
            layers.SetInputWeight(1, 0f);
            AnimationPlayableOutput.Create(graph, "Character", animator).SetSourcePlayable(layers);

            lastPosition = transform.position;
        }

        void OnDestroy()
        {
            if (graph.IsValid()) graph.Destroy();
        }

        void LateUpdate()
        {
            var dt = Time.deltaTime;
            if (dt <= 0f || !graph.IsValid()) return;

            // Locomotion: measure how fast the character is moving over the ground.
            var delta = transform.position - lastPosition;
            lastPosition = transform.position;
            delta.y = 0f;
            var raw = delta.magnitude / dt;
            if (raw > TeleportSpeed) raw = 0f;
            speed = Mathf.Lerp(speed, raw, 1f - Mathf.Exp(-SpeedSharpness * dt));

            walking = Mathf.SmoothStep(0f, 1f, speed / WalkFullSpeed);
            locomotion.SetInputWeight(0, 1f - walking);
            locomotion.SetInputWeight(1, walking);
            idleTime = Loop(idle, idleTime + dt);
            walkTime = Loop(walk, walkTime + dt * Mathf.Clamp(speed / WalkClipSpeed, MinWalkRate, MaxWalkRate));

            // Actions: the current one fades in, plays once and fades out; the
            // one it replaced keeps playing while it fades away under it.
            weights[0] = weights[1] = 0f;
            for (var i = 0; i < 2; i++)
            {
                ref var s = ref slots[i];
                if (!s.Active) continue;
                s.Time += dt;
                if (i != current && crossfade > 0f) s.Fade -= dt / crossfade;
                var weight = i == current ? s.Envelope() : Mathf.Min(s.Fade, s.Envelope());
                if (s.Time >= s.Length || weight <= 0f)
                {
                    Clear(i);
                    continue;
                }
                s.Playable.SetTime(s.Time);
                if (s.Moving)
                {
                    // A mixer's time doesn't carry to its inputs when time is set by hand.
                    s.Playable.GetInput(0).SetTime(s.Time);
                    s.Playable.GetInput(1).SetTime(s.Time);
                    SetMoving(s.Playable);
                }
                weights[i] = weight;
            }
            // The layer shows as strongly as the actions together; within it, they share by weight.
            var total = weights[0] + weights[1];
            layers.SetInputWeight(1, Mathf.Clamp01(total));
            for (var i = 0; i < 2; i++) actions.SetInputWeight(i, total > 0f ? weights[i] / total : 0f);

            graph.Evaluate();
        }

        static float Loop(AnimationClipPlayable playable, float time)
        {
            var length = playable.GetAnimationClip().length;
            if (length > 0f) time %= length;
            playable.SetTime(time);
            return time;
        }

        /// <summary>
        /// A clip of the character model by its action name (Idle, Walk,
        /// Jump), or null. Blender names each take <c>Rig|&lt;Action&gt;</c>.
        /// </summary>
        public static AnimationClip Clip(string name)
        {
            if (clips == null)
            {
                clips = new Dictionary<string, AnimationClip>();
                foreach (var clip in Resources.LoadAll<AnimationClip>(ModelPath))
                {
                    if (clip.name.StartsWith("__preview__", StringComparison.Ordinal)) continue;
                    var bar = clip.name.LastIndexOf('|');
                    clips[bar >= 0 ? clip.name.Substring(bar + 1) : clip.name] = clip;
                }
            }
            return clips.TryGetValue(name, out var found) ? found : null;
        }
    }
}
