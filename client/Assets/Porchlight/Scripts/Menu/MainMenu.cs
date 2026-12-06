using System;
using Porchlight.Client.UI;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Porchlight.Client.Menu
{
    /// <summary>
    /// The main menu, shown before the game connects: the title and three
    /// buttons over <see cref="PorchScene"/>. Enter fades to dark, removes
    /// the menu and its porch, and calls back to start the game. Settings
    /// is greyed out until there is a settings window. Exit quits (or
    /// leaves Play mode in the Editor). Return also enters. The title
    /// theme loops quietly underneath and fades out with the menu.
    /// </summary>
    public sealed class MainMenu : MonoBehaviour
    {
        const float FadeOutSeconds = 0.9f;  // matches .pl-menu-fade's transition
        const float MusicVolume = 0.35f;
        const float MusicFadeInSeconds = 4f;

        PorchScene porch;
        VisualElement root, fade;
        Button enter;
        Action onEnter;
        AudioSource music;
        float leaving = -1f;   // seconds since Enter was pressed, or -1

        /// <summary>Shows the menu. <paramref name="enterGame"/> runs once, behind the fade, when the player presses Enter.</summary>
        public static MainMenu Show(GameObject host, Camera camera, Action enterGame)
        {
            var menu = host.AddComponent<MainMenu>();
            menu.onEnter = enterGame;
            menu.porch = PorchScene.Create(camera);
            menu.Build();
            menu.PlayMusic();
            return menu;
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

            enter = MenuButton(column, "Enter", Enter, primary: true);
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
            UiRoot.OverlayLayer.Add(fade);

            enter.schedule.Execute(() => enter.Focus()).StartingIn(60);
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
            if (leaving < 0f)
            {
                if (music != null) music.volume = Mathf.MoveTowards(music.volume, MusicVolume, MusicVolume / MusicFadeInSeconds * Time.deltaTime);
                var kb = Keyboard.current;
                if (kb != null && (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame)) Enter();
                return;
            }

            // Walk toward the door while the screen goes dark, then hand over.
            leaving += Time.deltaTime;
            porch.Push = leaving / FadeOutSeconds;
            if (music != null) music.volume = Mathf.Min(music.volume, MusicVolume * (1f - leaving / FadeOutSeconds));
            if (leaving < FadeOutSeconds) return;

            Destroy(porch.gameObject);
            if (music != null) Destroy(music);
            root.RemoveFromHierarchy();
            onEnter?.Invoke();
            onEnter = null;
            // Lift the dark once the game has had a frame to build.
            fade.schedule.Execute(() => fade.AddToClassList("pl-menu-fade--clear")).StartingIn(100);
            fade.schedule.Execute(() => { fade.RemoveFromHierarchy(); Destroy(this); }).StartingIn(1400);
            leaving = float.MaxValue;
            enabled = false;
        }

        void Enter()
        {
            if (leaving >= 0f) return;
            leaving = 0f;
            root.AddToClassList("pl-menu--leaving");
            root.SetEnabled(false);
            fade.RemoveFromClassList("pl-menu-fade--clear");
        }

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
