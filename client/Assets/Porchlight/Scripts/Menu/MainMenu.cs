using System;
using System.Collections;
using Porchlight.Client.Networking;
using Porchlight.Client.UI;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace Porchlight.Client.Menu
{
    /// <summary>
    /// The main menu, shown before the game connects: the title, who the
    /// player is signed in as (their Steam name and avatar, or their
    /// development name), and three buttons over the porch in the <c>MainMenu</c> scene, which it loads
    /// additively. Enter signs in first, with a spinner on the button, while
    /// the porch stays up: the game calls <see cref="SignedIn"/> or
    /// <see cref="SignInFailed"/>. Once signed in, the camera walks to the
    /// door, the door creaks open, and the screen fades to dark as the
    /// camera steps through into the dark house; the menu then unloads its scene,
    /// removes itself and calls back to build the game, and the dark stays
    /// until the game calls <see cref="WorldReady"/>. Settings
    /// is greyed out until there is a settings window. Exit quits (or
    /// leaves Play mode in the Editor). Return also enters. The title
    /// theme loops quietly underneath and fades out with the menu.
    /// </summary>
    public sealed class MainMenu : MonoBehaviour
    {
        const string SceneName = "MainMenu";
        const float FadeOutSeconds = 0.9f;  // matches .pl-menu-fade's transition; ends with the walk-in
        const float MusicVolume = 0.35f;
        const float MusicFadeInSeconds = 4f;
        const float WorldWaitSeconds = 20f;  // lift the dark anyway after this

        Camera view;
        Scene scene;
        PorchScene porch;
        VisualElement root, fade;
        Button enter;
        VisualElement enterSpinner;
        Label status;
        bool signingIn, handedOver, worldReady;
        float darkSince;
        Action onSignIn;
        VisualElement avatar;
        string playerName;
        SteamSession steam;
        Action onEnter;
        AudioSource music;
        float leaving = -1f;   // seconds since sign-in was accepted, or -1
        bool fading;

        /// <summary>
        /// Shows the menu, signed in as <paramref name="name"/>: through
        /// <paramref name="steamSession"/>, whose avatar it shows, or with a
        /// development identity when that is null. <paramref name="signIn"/>
        /// runs each time the player presses Enter; answer it with
        /// <see cref="SignedIn"/> or <see cref="SignInFailed"/>.
        /// <paramref name="enterGame"/> runs once, behind the fade, after
        /// sign-in; answer it with <see cref="WorldReady"/>.
        /// </summary>
        public static MainMenu Show(GameObject host, Camera camera, string name, SteamSession steamSession,
            Action signIn, Action enterGame)
        {
            var menu = host.AddComponent<MainMenu>();
            menu.onSignIn = signIn;
            menu.onEnter = enterGame;
            menu.playerName = name ?? "";
            menu.steam = steamSession;
            menu.view = camera;
            menu.StartCoroutine(menu.Open());
            return menu;
        }

        IEnumerator Open()
        {
            yield return SceneManager.LoadSceneAsync(SceneName, LoadSceneMode.Additive);
            scene = SceneManager.GetSceneByName(SceneName);
            foreach (var go in scene.GetRootGameObjects())
                if (go.TryGetComponent(out porch)) break;
            if (porch != null) porch.Bind(view);
            else Debug.LogWarning($"No PorchScene on a root object of the {SceneName} scene");
            Build();
            PlayMusic();
        }

        void Build()
        {
            root = new VisualElement { name = "main-menu" };
            root.AddToClassList("pl-menu");
            root.AddToClassList("pl-sys--porch");
            root.AddToClassList("pl-menu--hidden"); // fades in on the next frame

            var column = new VisualElement();
            column.AddToClassList("pl-menu__column");
            root.Add(column);

            var title = new Label("Porchlight");
            title.AddToClassList("pl-menu__title");
            column.Add(title);
            var tagline = new Label("Leave the light on.");
            tagline.AddToClassList("pl-menu__tagline");
            column.Add(tagline);

            column.Add(BuildProfile());

            enter = MenuButton(column, "Enter", Enter, primary: true);
            enterSpinner = Spinner();
            enterSpinner.AddToClassList("pl-menu__btn-spinner");
            enterSpinner.style.display = DisplayStyle.None;
            enter.Add(enterSpinner);
            status = new Label();
            status.AddToClassList("pl-menu__status");
            status.style.display = DisplayStyle.None;
            column.Add(status);
            var settings = MenuButton(column, "Settings", null);
            settings.SetEnabled(false);
            settings.tooltip = "Coming later";
            MenuButton(column, "Exit", Quit);

            var version = new Label($"Prototype {Application.version}");
            version.AddToClassList("pl-menu__version");
            root.Add(version);

            UiRoot.OverlayLayer.Add(root);
            root.schedule.Execute(() => root.RemoveFromClassList("pl-menu--hidden")).StartingIn(50);

            fade = new VisualElement { name = "menu-fade", pickingMode = PickingMode.Ignore };
            fade.AddToClassList("pl-menu-fade");
            fade.AddToClassList("pl-menu-fade--clear");
            var fadeSpinner = Spinner();
            fadeSpinner.AddToClassList("pl-menu-fade__spinner");
            fade.Add(fadeSpinner);
            UiRoot.OverlayLayer.Add(fade);

            enter.schedule.Execute(() => enter.Focus()).StartingIn(60);
        }

        // Who the player is signed in as: avatar, then a small caption over
        // their name. Without an avatar (yet), the first letter of the name.
        VisualElement BuildProfile()
        {
            var profile = new VisualElement();
            profile.AddToClassList("pl-menu__profile");
            if (steam != null) profile.tooltip = "Your Steam name and avatar. Change them in Steam.";

            avatar = new VisualElement();
            avatar.AddToClassList("pl-menu__avatar");
            var initial = new Label(playerName.Length > 0 ? playerName.Substring(0, 1).ToUpperInvariant() : "?");
            initial.AddToClassList("pl-menu__avatar-initial");
            avatar.Add(initial);
            profile.Add(avatar);

            var text = new VisualElement();
            text.AddToClassList("pl-menu__profile-text");
            var caption = new Label(steam != null ? "SIGNED IN WITH STEAM" : "DEVELOPMENT SIGN-IN");
            caption.AddToClassList("pl-menu__label");
            caption.AddToClassList("pl-menu__profile-caption");
            text.Add(caption);
            var name = new Label(playerName);
            name.AddToClassList("pl-menu__profile-name");
            text.Add(name);
            profile.Add(text);

            if (steam != null)
            {
                if (steam.Avatar != null) ShowAvatar();
                else steam.AvatarLoaded += ShowAvatar;
            }
            return profile;
        }

        void ShowAvatar()
        {
            if (avatar == null || steam == null || steam.Avatar == null) return;
            avatar.style.backgroundImage = new StyleBackground(steam.Avatar);
            avatar.AddToClassList("pl-menu__avatar--image");
        }

        void OnDestroy()
        {
            if (steam != null) steam.AvatarLoaded -= ShowAvatar;
        }

        // The title theme, looped quietly under the menu.
        void PlayMusic()
        {
            var clip = Resources.Load<AudioClip>("Music/TitleTheme");
            if (clip == null) return;
            music = gameObject.AddComponent<AudioSource>();
            music.clip = clip;
            music.loop = true;
            music.spatialBlend = 0f;
            music.volume = 0f;
            music.Play();
        }

        // A ring with one side open, turning while it is on screen.
        static VisualElement Spinner()
        {
            var spinner = new VisualElement { pickingMode = PickingMode.Ignore };
            spinner.AddToClassList("pl-spinner");
            spinner.schedule.Execute(() =>
                spinner.style.rotate = new Rotate(new Angle(Time.unscaledTime * 300f % 360f))).Every(16);
            return spinner;
        }

        static Button MenuButton(VisualElement parent, string text, Action click, bool primary = false)
        {
            var b = new Button(click) { text = text };
            b.AddToClassList("pl-btn");
            b.AddToClassList("pl-menu__btn");
            if (primary) b.AddToClassList("pl-btn--primary");
            parent.Add(b);
            return b;
        }

        void Update()
        {
            if (root == null) return; // still loading
            if (handedOver)
            {
                // Dark, while the game builds the neighborhood behind it.
                darkSince += Time.unscaledDeltaTime;
                if (darkSince > 0.6f) fade.AddToClassList("pl-menu-fade--waiting");
                if (worldReady || darkSince > WorldWaitSeconds) LiftFade();
                return;
            }
            if (leaving < 0f)
            {
                if (music != null) music.volume = Mathf.MoveTowards(music.volume, MusicVolume, MusicVolume / MusicFadeInSeconds * Time.deltaTime);
                var kb = Keyboard.current;
                if (kb != null && (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame)) Enter();
                return;
            }

            // Walk up to the door and in through it, going dark on the way through, then hand over.
            leaving += Time.deltaTime;
            if (porch != null) porch.Push = leaving / PorchScene.WalkInSeconds;
            if (music != null) music.volume = Mathf.Min(music.volume, MusicVolume * (1f - leaving / PorchScene.WalkInSeconds));
            if (!fading && leaving >= PorchScene.WalkInSeconds - FadeOutSeconds)
            {
                fading = true;
                fade.RemoveFromClassList("pl-menu-fade--clear");
            }
            if (leaving < PorchScene.WalkInSeconds) return;

            if (scene.isLoaded) SceneManager.UnloadSceneAsync(scene);
            if (music != null) Destroy(music);
            root.RemoveFromHierarchy();
            handedOver = true;
            darkSince = 0f;
            onEnter?.Invoke();
            onEnter = null;
        }

        void LiftFade()
        {
            enabled = false;
            fade.RemoveFromClassList("pl-menu-fade--waiting");
            fade.AddToClassList("pl-menu-fade--clear");
            fade.schedule.Execute(() => { fade.RemoveFromHierarchy(); Destroy(this); }).StartingIn(1000);
        }

        // Enter signs in; the porch stays until the server says yes.
        void Enter()
        {
            if (signingIn || leaving >= 0f || root == null) return;
            signingIn = true; // Enter ignores presses until this is answered
            enter.text = "Signing in";
            enterSpinner.style.display = DisplayStyle.Flex;
            SetStatus(null);
            onSignIn?.Invoke();
        }

        /// <summary>The server accepted sign-in: walk in through the door and fade out.</summary>
        public void SignedIn()
        {
            if (!signingIn) return;
            signingIn = false;
            enterSpinner.style.display = DisplayStyle.None;
            SetStatus(null);
            leaving = 0f;
            root.AddToClassList("pl-menu--leaving");
            root.SetEnabled(false);
        }

        /// <summary>Sign-in was refused: say why, and let the player try again.</summary>
        public void SignInFailed(string message)
        {
            if (!signingIn) return;
            signingIn = false;
            enter.text = "Try again";
            enterSpinner.style.display = DisplayStyle.None;
            SetStatus(message, error: true);
            enter.Focus();
        }

        /// <summary>
        /// While signing in, a line under Enter about how it is going (for
        /// example that the server can't be reached yet), or null for none.
        /// </summary>
        public void SetStatus(string message, bool error = false)
        {
            if (status == null) return;
            status.text = message ?? "";
            status.style.display = string.IsNullOrEmpty(message) ? DisplayStyle.None : DisplayStyle.Flex;
            status.EnableInClassList("pl-menu__status--error", error);
        }

        /// <summary>Whether the server has accepted sign-in.</summary>
        public bool HasSignedIn => leaving >= 0f;

        /// <summary>The neighborhood is built: lift the dark.</summary>
        public void WorldReady() => worldReady = true;

        static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}
