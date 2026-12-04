using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Rect = UnityEngine.Rect;

namespace Porchlight.Client.DevTools
{
    /// <summary>
    /// A pull-down console for admin and debug commands, opened with the
    /// backquote key (`). Commands register a name, a usage line and a
    /// handler; type "help" to list them. Up and down recall earlier lines.
    ///
    /// Commands here run on the client. Anything that changes the world
    /// (coins, rent, mail) must become a request the server checks, not a
    /// client command. Placeholder IMGUI until there is real UI.
    /// </summary>
    public sealed class DevConsole : MonoBehaviour
    {
        const string InputControl = "DevConsoleInput";
        const int MaxLines = 200;
        const int MaxHistory = 50;
        const float SlideSeconds = 0.12f;

        sealed class Command
        {
            public string Name, Usage, Help;
            public Func<string[], string> Run;
        }

        /// <summary>True while the console is pulled down; game keys are ignored then.</summary>
        public static bool IsOpen { get; private set; }

        static readonly Dictionary<string, Command> commands = new(StringComparer.OrdinalIgnoreCase);

        readonly List<string> lines = new();
        readonly List<string> history = new();
        int historyIndex;
        string input = "";
        float shown; // 0 hidden, 1 fully down
        bool focusInput;
        Vector2 scroll;
        GUIStyle lineStyle, inputStyle;
        Texture2D backdrop;

        /// <summary>
        /// Adds a command. <paramref name="run"/> gets the words after the
        /// command name and returns a line to print, or null for none. Throw
        /// <see cref="ArgumentException"/> to print its message and the usage.
        /// </summary>
        public static void Register(string name, string usage, string help, Func<string[], string> run) =>
            commands[name] = new Command { Name = name, Usage = usage, Help = help, Run = run };

        void Awake()
        {
            Register("help", "help [command]", "Lists commands, or explains one.", Help);
            Register("clear", "clear", "Clears the console.", _ => { lines.Clear(); return null; });
            Print("Porchlight console. Type help for commands.");
        }

        void OnDestroy() => IsOpen = false;

        public void Print(string line)
        {
            foreach (var l in line.Split('\n')) lines.Add(l);
            if (lines.Count > MaxLines) lines.RemoveRange(0, lines.Count - MaxLines);
            scroll.y = float.MaxValue;
        }

        void Update()
        {
            var goal = IsOpen ? 1f : 0f;
            shown = Mathf.MoveTowards(shown, goal, Time.unscaledDeltaTime / SlideSeconds);
        }

        void SetOpen(bool open)
        {
            IsOpen = open;
            focusInput = open;
            if (!open) GUIUtility.keyboardControl = 0;
        }

        void OnGUI()
        {
            Hud.BeginGUI();
            // The toggle is read from IMGUI events rather than the Input
            // System, so the same press can't open and close it in one frame,
            // and the backquote never lands in the text field.
            var e = Event.current;
            if (e.type == EventType.KeyDown)
            {
                if (e.keyCode == KeyCode.BackQuote && (IsOpen || GUIUtility.keyboardControl == 0))
                {
                    SetOpen(!IsOpen);
                    e.Use();
                }
                else if (e.character == '`' && IsOpen) e.Use();
                else if (e.keyCode == KeyCode.Escape && IsOpen) { SetOpen(false); e.Use(); }
            }

            if (shown <= 0f && !IsOpen) return;
            EnsureStyles();
            GUI.depth = -100; // draw over the other windows

            var height = Mathf.Round(Hud.Height * 0.4f);
            var area = new Rect(0, -height * (1f - shown), Hud.Width, height);
            GUI.DrawTexture(area, backdrop);

            if (IsOpen && e.type == EventType.KeyDown && GUI.GetNameOfFocusedControl() == InputControl)
            {
                if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) { Submit(); e.Use(); }
                else if (e.keyCode == KeyCode.UpArrow) { Recall(-1); e.Use(); }
                else if (e.keyCode == KeyCode.DownArrow) { Recall(1); e.Use(); }
                else if (e.keyCode == KeyCode.Tab) { Complete(); e.Use(); }
            }

            const float pad = 8f, inputHeight = 24f;
            GUILayout.BeginArea(new Rect(area.x + pad, area.y + pad, area.width - pad * 2, area.height - pad * 2));
            scroll = GUILayout.BeginScrollView(scroll, GUILayout.Height(area.height - pad * 3 - inputHeight));
            foreach (var l in lines) GUILayout.Label(l, lineStyle);
            GUILayout.EndScrollView();
            GUI.SetNextControlName(InputControl);
            input = GUILayout.TextField(input, inputStyle, GUILayout.Height(inputHeight));
            GUILayout.EndArea();

            if (focusInput && e.type == EventType.Repaint)
            {
                GUI.FocusControl(InputControl);
                focusInput = false;
            }
        }

        void Submit()
        {
            var line = input.Trim();
            input = "";
            if (line.Length == 0) return;
            if (history.Count == 0 || history[^1] != line) history.Add(line);
            if (history.Count > MaxHistory) history.RemoveAt(0);
            historyIndex = history.Count;
            Print($"> {line}");
            Execute(line);
        }

        /// <summary>Runs one command line, printing its result or error.</summary>
        public void Execute(string line)
        {
            var words = line.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            if (words.Length == 0) return;
            if (!commands.TryGetValue(words[0], out var cmd))
            {
                Print($"Unknown command \"{words[0]}\". Type help for a list.");
                return;
            }
            try
            {
                var result = cmd.Run(words.Skip(1).ToArray());
                if (!string.IsNullOrEmpty(result)) Print(result);
            }
            catch (ArgumentException ex)
            {
                Print($"{ex.Message}\nUsage: {cmd.Usage}");
            }
            catch (Exception ex)
            {
                Print($"{cmd.Name} failed: {ex.Message}");
                Debug.LogException(ex);
            }
        }

        void Recall(int step)
        {
            if (history.Count == 0) return;
            historyIndex = Mathf.Clamp(historyIndex + step, 0, history.Count);
            input = historyIndex < history.Count ? history[historyIndex] : "";
            MoveCaretToEnd();
        }

        void Complete()
        {
            var prefix = input.TrimStart();
            if (prefix.Length == 0 || prefix.Contains(' ')) return;
            var matches = commands.Keys.Where(k => k.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).OrderBy(k => k).ToList();
            if (matches.Count == 1) { input = matches[0] + " "; MoveCaretToEnd(); }
            else if (matches.Count > 1) Print(string.Join("  ", matches));
        }

        void MoveCaretToEnd()
        {
            var editor = (TextEditor)GUIUtility.GetStateObject(typeof(TextEditor), GUIUtility.keyboardControl);
            editor.text = input;
            editor.MoveTextEnd();
        }

        static string Help(string[] args)
        {
            if (args.Length > 0)
            {
                if (!commands.TryGetValue(args[0], out var c)) throw new ArgumentException($"No command called \"{args[0]}\".");
                return $"{c.Usage}\n  {c.Help}";
            }
            return string.Join("\n", commands.Values.OrderBy(c => c.Name).Select(c => $"{c.Usage,-36} {c.Help}"));
        }

        void EnsureStyles()
        {
            if (lineStyle != null) return;
            var font = Font.CreateDynamicFontFromOSFont(new[] { "Consolas", "Courier New" }, 14);
            lineStyle = new GUIStyle(GUI.skin.label)
            {
                font = font, fontSize = 14, wordWrap = true, richText = false,
                margin = new RectOffset(0, 0, 0, 0), padding = new RectOffset(2, 2, 1, 1),
                normal = { textColor = new Color(0.92f, 0.9f, 0.82f) },
            };
            inputStyle = new GUIStyle(GUI.skin.textField) { font = font, fontSize = 14, alignment = TextAnchor.MiddleLeft };
            backdrop = new Texture2D(1, 1);
            backdrop.SetPixel(0, 0, new Color(0.06f, 0.06f, 0.09f, 0.88f));
            backdrop.Apply();
        }
    }
}
