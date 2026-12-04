using System;
using System.Collections.Generic;
using UnityEngine;

namespace Porchlight.Client.World
{
    /// <summary>One row of a right-click menu. A row without an action is a plain label.</summary>
    public readonly struct MenuOption
    {
        public readonly string Label;
        public readonly Action Action;

        public MenuOption(string label, Action action = null)
        {
            Label = label;
            Action = action;
        }
    }

    /// <summary>
    /// A thing in the world the player can use: double-click does its main
    /// action and right-click opens its menu (see WorldInteraction). While
    /// the pointer is over it, it brightens and gently swells so it reads as
    /// interactable. Adds a box collider around its renderers if it has none.
    /// </summary>
    public sealed class Interactable : MonoBehaviour
    {
        const float HoverBrighten = 0.22f;   // how much brighter, at full hover
        const float HoverSwell = 0.03f;      // peak extra scale while hovered
        const float PulseSpeed = 5f;         // radians per second for the swell
        const float FadeSpeed = 8f;          // how fast hover eases in and out

        /// <summary>Title of the right-click menu.</summary>
        public string Title;

        /// <summary>The double-click action, or null.</summary>
        public Action Primary;

        /// <summary>Fills the right-click menu. Called every frame the menu is open, so rows stay live.</summary>
        public Action<List<MenuOption>> BuildMenu;

        Renderer[] renderers;
        MaterialPropertyBlock block;
        Vector3 baseScale;
        bool hovered;
        float hover;     // 0..1, eased
        float pulse;

        void Awake()
        {
            renderers = GetComponentsInChildren<Renderer>();
            block = new MaterialPropertyBlock();
            baseScale = transform.localScale;
            if (GetComponent<Collider>() == null) FitCollider();
        }

        void OnDisable()
        {
            hovered = false;
            hover = 0f;
            Apply();
        }

        public void SetHovered(bool on) => hovered = on;

        void Update()
        {
            var target = hovered ? 1f : 0f;
            if (Mathf.Approximately(hover, target) && !hovered) return;
            hover = Mathf.MoveTowards(hover, target, FadeSpeed * Time.deltaTime);
            pulse = hovered ? pulse + PulseSpeed * Time.deltaTime : 0f;
            Apply();
        }

        void Apply()
        {
            var tint = 1f + HoverBrighten * hover;
            foreach (var r in renderers)
            {
                if (r == null) continue;
                r.GetPropertyBlock(block);
                block.SetColor("_BaseColor", new Color(tint, tint, tint, 1f));
                r.SetPropertyBlock(block);
            }
            var swell = 1f + HoverSwell * hover * (0.5f + 0.5f * Mathf.Sin(pulse));
            transform.localScale = baseScale * swell;
        }

        /// <summary>A box collider around every renderer, in this object's space, so the whole thing is easy to point at.</summary>
        void FitCollider()
        {
            if (renderers.Length == 0) return;
            var toLocal = transform.worldToLocalMatrix;
            var min = Vector3.positiveInfinity;
            var max = Vector3.negativeInfinity;
            foreach (var r in renderers)
            {
                var b = r.bounds;
                for (var i = 0; i < 8; i++)
                {
                    var corner = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    var p = toLocal.MultiplyPoint3x4(corner);
                    min = Vector3.Min(min, p);
                    max = Vector3.Max(max, p);
                }
            }
            var box = gameObject.AddComponent<BoxCollider>();
            box.center = (min + max) * 0.5f;
            box.size = max - min;
        }
    }
}
