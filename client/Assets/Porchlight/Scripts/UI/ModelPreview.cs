using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace Porchlight.Client.UI
{
    /// <summary>
    /// A 3D model shown in the UI, which the player can turn by holding the
    /// left button and dragging, and zoom with the scroll wheel; a
    /// double-click puts it back. It turns slowly on its own until the
    /// player takes hold of it, and again a few seconds after they let go.
    ///
    /// The model stands on a little stage far below the world, filmed by
    /// its own camera into a texture that this element draws. The stage's
    /// camera renders only while <see cref="Active"/> is on. It lights the
    /// model the same way at any time of day: while it renders, the sun is
    /// set to a fixed daylight and the fog is off, and both are put back
    /// before the world is drawn.
    /// </summary>
    public sealed class ModelPreview : VisualElement
    {
        static readonly Vector3 StagePosition = new Vector3(0f, -3000f, 0f);
        const float StageSpacing = 100f;    // between the stages of previews open at once
        static int stages;
        static readonly Color SunColor = new Color(1f, 0.96f, 0.9f);
        const float Radius = 0.5f;          // every model is scaled to fit a ball this size
        const float FieldOfView = 30f;
        const float Elevation = 22f;        // how far above the model the camera looks from
        const float StartYaw = 35f;
        const float SpinSpeed = 18f;        // degrees a second while it turns on its own
        const float SpinAfter = 4f;         // seconds after letting go before it turns again
        const float DragSpeed = 0.45f;      // degrees per pointer unit
        const float MinZoom = 0.55f, MaxZoom = 2.2f;

        GameObject stage;
        Transform pivot;
        Camera cam;
        GameObject model;
        RenderTexture texture;
        bool active;

        float yaw = StartYaw, pitch, zoom = 1f;
        bool dragging;
        int dragPointer;
        Vector2 dragLast;
        float idleSince = float.NegativeInfinity; // when the player last let go, or never

        // The sun's look, kept while the stage camera renders so it can be put back.
        Light sun;
        Color savedSunColor;
        float savedSunIntensity;
        Quaternion savedSunRotation;
        bool savedFog;

        public ModelPreview()
        {
            AddToClassList("pl-preview");
            RegisterCallback<PointerDownEvent>(OnDown);
            RegisterCallback<PointerMoveEvent>(OnMove);
            RegisterCallback<PointerUpEvent>(OnUp);
            RegisterCallback<PointerCaptureOutEvent>(_ => dragging = false);
            RegisterCallback<WheelEvent>(OnWheel);
            RegisterCallback<GeometryChangedEvent>(_ => FitTexture());
            RegisterCallback<DetachFromPanelEvent>(_ => Dispose());
            schedule.Execute(Tick).Every(0);
        }

        /// <summary>Whether the stage camera renders. Turn it off while the preview can't be seen.</summary>
        public bool Active
        {
            get => active;
            set
            {
                active = value;
                if (stage != null) stage.SetActive(value);
            }
        }

        /// <summary>
        /// Replaces the model with one made by <paramref name="build"/> under
        /// the transform it is given, and puts the view back to its start.
        /// The model is scaled to fill the view, whatever its real size.
        /// </summary>
        public void Show(Func<Transform, GameObject> build)
        {
            EnsureStage();
            if (model != null) Object.Destroy(model);
            yaw = StartYaw;
            pitch = 0f;
            zoom = 1f;
            idleSince = float.NegativeInfinity;

            // Build it unturned, then scale and centre it on the pivot.
            pivot.localRotation = Quaternion.identity;
            var holder = new GameObject("Model").transform;
            holder.SetParent(pivot, false);
            model = holder.gameObject;
            build(holder);
            var renderers = holder.GetComponentsInChildren<Renderer>();
            if (renderers.Length > 0)
            {
                var bounds = renderers[0].bounds;
                foreach (var r in renderers) bounds.Encapsulate(r.bounds);
                var scale = bounds.extents.magnitude > 0f ? Radius / bounds.extents.magnitude : 1f;
                holder.localScale = Vector3.one * scale;
                holder.localPosition = -(bounds.center - pivot.position) * scale;
                foreach (var r in renderers)
                {
                    r.shadowCastingMode = ShadowCastingMode.Off;
                    r.receiveShadows = false;
                }
            }
            Apply();
        }

        // ---- Stage ----

        void EnsureStage()
        {
            if (stage != null) return;
            stage = new GameObject("Model preview stage");
            stage.transform.position = StagePosition + Vector3.right * (StageSpacing * stages++);
            pivot = new GameObject("Pivot").transform;
            pivot.SetParent(stage.transform, false);

            cam = new GameObject("Preview camera").AddComponent<Camera>();
            cam.transform.SetParent(stage.transform, false);
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
            cam.fieldOfView = FieldOfView;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 12f; // the world is far out of reach
            cam.allowHDR = false;
            cam.depth = -10f;
            var data = cam.GetUniversalAdditionalCameraData();
            data.renderShadows = false;
            data.renderPostProcessing = false;
            data.antialiasing = AntialiasingMode.None;

            // A soft light from beside the camera, so the side facing the player is never dark.
            var fill = new GameObject("Fill light").AddComponent<Light>();
            fill.transform.SetParent(cam.transform, false);
            fill.transform.localPosition = new Vector3(-1.2f, 0.8f, 0f);
            fill.type = LightType.Point;
            fill.range = 8f;
            fill.intensity = 1.6f;
            fill.color = new Color(1f, 0.97f, 0.92f);
            fill.shadows = LightShadows.None;

            RenderPipelineManager.beginCameraRendering += OnBeginCamera;
            RenderPipelineManager.endCameraRendering += OnEndCamera;
            FitTexture();
            stage.SetActive(active);
        }

        void Dispose()
        {
            RenderPipelineManager.beginCameraRendering -= OnBeginCamera;
            RenderPipelineManager.endCameraRendering -= OnEndCamera;
            if (stage != null) Object.Destroy(stage);
            stage = null;
            if (texture != null)
            {
                texture.Release();
                Object.Destroy(texture);
            }
            texture = null;
        }

        /// <summary>Sizes the texture to the element, at twice its pixels so edges stay smooth.</summary>
        void FitTexture()
        {
            if (cam == null) return;
            var size = contentRect.size;
            if (float.IsNaN(size.x) || size.x < 1f || size.y < 1f) return;
            var scale = 2f * Hud.Scale;
            var w = Mathf.Clamp(Mathf.RoundToInt(size.x * scale), 16, 2048);
            var h = Mathf.Clamp(Mathf.RoundToInt(size.y * scale), 16, 2048);
            if (texture != null && texture.width == w && texture.height == h) return;
            if (texture != null)
            {
                cam.targetTexture = null;
                texture.Release();
                Object.Destroy(texture);
            }
            texture = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { name = "Model preview", antiAliasing = 2 };
            cam.targetTexture = texture;
            cam.aspect = (float)w / h;
            style.backgroundImage = Background.FromRenderTexture(texture);
        }

        void OnBeginCamera(ScriptableRenderContext context, Camera c)
        {
            if (c != cam) return;
            savedFog = RenderSettings.fog;
            RenderSettings.fog = false;
            sun = RenderSettings.sun;
            if (sun == null) return;
            savedSunColor = sun.color;
            savedSunIntensity = sun.intensity;
            savedSunRotation = sun.transform.rotation;
            sun.color = SunColor;
            sun.intensity = 1.15f;
            sun.transform.rotation = cam.transform.rotation * Quaternion.Euler(28f, -40f, 0f);
        }

        void OnEndCamera(ScriptableRenderContext context, Camera c)
        {
            if (c != cam) return;
            RenderSettings.fog = savedFog;
            if (sun == null) return;
            sun.color = savedSunColor;
            sun.intensity = savedSunIntensity;
            sun.transform.rotation = savedSunRotation;
        }

        // ---- Turning and zooming ----

        void Tick()
        {
            if (stage == null || !active) return;
            if (!dragging && Time.unscaledTime - idleSince > SpinAfter)
            {
                yaw += SpinSpeed * Time.unscaledDeltaTime;
                Apply();
            }
        }

        void Apply()
        {
            if (pivot == null) return;
            var view = Quaternion.Euler(Elevation, 0f, 0f);
            // Turning sideways spins the model about its own up; dragging up
            // and down tips it toward or away from the camera.
            pivot.localRotation = Quaternion.AngleAxis(pitch, view * Vector3.right) * Quaternion.AngleAxis(yaw, Vector3.up);
            var distance = Radius / Mathf.Sin(FieldOfView * 0.5f * Mathf.Deg2Rad) * 1.08f * zoom;
            cam.transform.localPosition = view * new Vector3(0f, 0f, -distance);
            cam.transform.localRotation = view;
        }

        void OnDown(PointerDownEvent e)
        {
            if (e.button != 0) return;
            if (e.clickCount == 2)
            {
                yaw = StartYaw;
                pitch = 0f;
                zoom = 1f;
                idleSince = float.NegativeInfinity;
                Apply();
                return;
            }
            dragging = true;
            dragPointer = e.pointerId;
            dragLast = e.position;
            this.CapturePointer(e.pointerId);
            AddToClassList("pl-preview--grabbing");
            e.StopPropagation();
        }

        void OnMove(PointerMoveEvent e)
        {
            if (!dragging || !this.HasPointerCapture(dragPointer)) return;
            var delta = (Vector2)e.position - dragLast;
            dragLast = e.position;
            yaw -= delta.x * DragSpeed;
            pitch = Mathf.Clamp(pitch - delta.y * DragSpeed, -80f, 80f);
            Apply();
        }

        void OnUp(PointerUpEvent e)
        {
            if (!dragging || e.pointerId != dragPointer) return;
            dragging = false;
            idleSince = Time.unscaledTime;
            if (this.HasPointerCapture(dragPointer)) this.ReleasePointer(dragPointer);
            RemoveFromClassList("pl-preview--grabbing");
        }

        void OnWheel(WheelEvent e)
        {
            zoom = Mathf.Clamp(zoom * (1f + e.delta.y * 0.04f), MinZoom, MaxZoom);
            idleSince = Time.unscaledTime;
            Apply();
            e.StopPropagation();
        }
    }
}
