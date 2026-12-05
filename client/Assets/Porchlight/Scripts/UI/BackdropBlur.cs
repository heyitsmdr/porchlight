using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine.Rendering.Universal;

namespace Porchlight.Client.UI
{
    /// <summary>
    /// A softly blurred copy of the world for window backgrounds. Each
    /// frame, after post-processing, a pass halves the camera image
    /// <see cref="Halvings"/> times with bilinear filtering (each halving
    /// averages 2×2 pixels) into a small texture. Windows show it lined up
    /// with their own position, darkened by a tint (see
    /// <see cref="Window"/> and <c>.pl-window__backdrop</c> in the
    /// stylesheet), which reads as frosted glass. The UI itself is drawn
    /// after this pass, so windows never blur themselves.
    ///
    /// The pass is queued on the game camera's renderer each frame, so no
    /// renderer asset needs a renderer feature.
    /// </summary>
    public sealed class BackdropBlur : MonoBehaviour
    {
        [Tooltip("How many times the image is halved. 2 is a quarter-size image: a very slight blur. Each step more doubles the blur.")]
        [Range(1, 4)] [SerializeField] int halvings = 2;

        Camera view;
        BlurPass pass;
        RenderTexture texture;
        RTHandle handle;

        public int Halvings => halvings;

        public void Bind(Camera camera) => view = camera;

        void OnEnable()
        {
            pass = new BlurPass();
            RenderPipelineManager.beginCameraRendering += OnBeginCamera;
        }

        void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= OnBeginCamera;
            WindowManager.SetBackdrop(null);
            Release();
        }

        void Update()
        {
            var w = Mathf.Max(1, Screen.width >> halvings);
            var h = Mathf.Max(1, Screen.height >> halvings);
            if (texture != null && texture.width == w && texture.height == h) return;

            Release();
            // No alpha channel, so the UI always samples it as opaque. Float
            // rather than 8-bit sRGB, so it keeps the camera's linear colour.
            texture = new RenderTexture(w, h, GraphicsFormat.B10G11R11_UFloatPack32, GraphicsFormat.None)
            {
                name = "UI backdrop",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
            };
            texture.Create();
            handle = RTHandles.Alloc(texture);
            WindowManager.SetBackdrop(texture);
        }

        void Release()
        {
            if (handle != null) RTHandles.Release(handle);
            handle = null;
            if (texture != null) Destroy(texture);
            texture = null;
        }

        void OnBeginCamera(ScriptableRenderContext context, Camera camera)
        {
            if (camera != view || handle == null || !(WindowManager.AnyOpen || Frosted.Any)) return;
            pass.Target = handle;
            pass.Halvings = halvings;
            camera.GetUniversalAdditionalCameraData().scriptableRenderer.EnqueuePass(pass);
        }

        sealed class BlurPass : ScriptableRenderPass
        {
            public RTHandle Target;
            public int Halvings;

            public BlurPass() => renderPassEvent = RenderPassEvent.AfterRenderingPostProcessing;

            public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
            {
                var resources = frameData.Get<UniversalResourceData>();
                if (resources.isActiveTargetBackBuffer) return; // nothing to read back

                var source = resources.activeColorTexture;
                var desc = renderGraph.GetTextureDesc(source);
                int w = desc.width, h = desc.height;
                for (var i = 1; i < Halvings; i++)
                {
                    w = Mathf.Max(1, w / 2);
                    h = Mathf.Max(1, h / 2);
                    var half = renderGraph.CreateTexture(new TextureDesc(w, h)
                    {
                        colorFormat = desc.colorFormat,
                        filterMode = FilterMode.Bilinear,
                        wrapMode = TextureWrapMode.Clamp,
                        name = "UI backdrop " + i,
                    });
                    renderGraph.AddBlitPass(source, half, Vector2.one, Vector2.zero, passName: "UI backdrop halve");
                    source = half;
                }
                renderGraph.AddBlitPass(source, renderGraph.ImportTexture(Target), Vector2.one, Vector2.zero,
                    passName: "UI backdrop");
            }
        }
    }
}
