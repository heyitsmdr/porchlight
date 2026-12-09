using System.Collections.Generic;

namespace Porchlight.Client.Animation
{
    /// <summary>
    /// A one-off animation a character plays over whatever it is doing
    /// (walking or standing): a jump now, and later digging, waving or
    /// knocking on a door. Each is a clip of the <c>Character</c> model,
    /// made in art/blender/models/character.py, plus how it blends in and
    /// out. Play one with <see cref="CharacterAnimator.Play"/>.
    /// </summary>
    public sealed class CharacterAction
    {
        /// <summary>The name used on the wire and in <see cref="CharacterActions.Find"/>.</summary>
        public readonly string Id;

        /// <summary>
        /// The clips' action names in the model (the take after <c>Rig|</c>).
        /// With more than one, each play picks a different one from the
        /// last (mirrored versions of the jump), so repeats don't look canned.
        /// </summary>
        public readonly IReadOnlyList<string> Clips;

        /// <summary>
        /// Optional versions of <see cref="Clips"/>, one for each, for doing
        /// the action on the move (a running jump, whose legs leap out of a
        /// stride). While it plays, each is blended with its standing clip
        /// by how fast the character is going, the same way Walk blends
        /// over Idle. Null when the action looks the same either way.
        /// </summary>
        public readonly IReadOnlyList<string> MovingClips;

        /// <summary>Seconds to blend in from, and back out to, the base pose.</summary>
        public readonly float FadeIn, FadeOut;

        /// <summary>
        /// Whether the rest of the street sees it: the local player's
        /// shared actions are sent to the server as an <c>Emote</c>.
        /// </summary>
        public readonly bool Shared;

        /// <summary>
        /// Seconds into the action after which playing it again starts it
        /// over, crossfading from where it is; before that, playing it again
        /// is ignored. Infinity (the default) means it always plays out.
        /// </summary>
        public readonly float RestartAfter;

        public CharacterAction(string id, string[] clips, float fadeIn = 0.1f, float fadeOut = 0.15f,
            bool shared = false, float restartAfter = float.PositiveInfinity, string[] movingClips = null)
        {
            Id = id;
            Clips = clips;
            MovingClips = movingClips;
            FadeIn = fadeIn;
            FadeOut = fadeOut;
            Shared = shared;
            RestartAfter = restartAfter;
        }
    }

    /// <summary>
    /// Every <see cref="CharacterAction"/>. To add one: key its clip in
    /// character.py, rebuild the model, and add a line here. Shared ones
    /// also need their id in the server's <c>emotes</c> list
    /// (server/internal/sim/residents.go).
    /// </summary>
    public static class CharacterActions
    {
        /// <summary>
        /// A hop, led by the left or the right arm in turn. Another jump can
        /// start from its touch-down (0.53 s in, JUMP_CHAIN_FRAME in
        /// character.py), so tapping Space quickly chains jumps without
        /// waiting for the landing to settle. On the move it blends into a
        /// running leap, so the legs don't snap straight mid-stride.
        /// </summary>
        public static readonly CharacterAction Jump = new CharacterAction("jump", new[] { "JumpLeft", "JumpRight" },
            fadeIn: 0.04f, fadeOut: 0.1f, shared: true, restartAfter: 0.53f,
            movingClips: new[] { "JumpRunLeft", "JumpRunRight" });

        static readonly Dictionary<string, CharacterAction> byId = new Dictionary<string, CharacterAction>();

        static CharacterActions()
        {
            foreach (var a in new[] { Jump }) byId[a.Id] = a;
        }

        /// <summary>The action with this id, or null if this client doesn't know it.</summary>
        public static CharacterAction Find(string id) => id != null && byId.TryGetValue(id, out var a) ? a : null;
    }
}
