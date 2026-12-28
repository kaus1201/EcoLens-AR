using System;
using Unity.Collections;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace EcoLens.CameraCapture
{
    /// <summary>
    /// Captures the current AR camera frame (via <see cref="ARCameraManager"/> on device,
    /// with a <see cref="Camera"/> render fallback in Editor) and encodes it to upright JPEG bytes.
    /// </summary>
    public class CameraManager : MonoBehaviour
    {
        [Header("Dependencies")]
        [SerializeField] private ARCameraManager arCameraManager;
        [SerializeField] private Camera targetCamera;

        [Header("Encoding Settings")]
        [Tooltip("Maximum pixel length of the longest side before JPEG encoding.")]
        [SerializeField, Range(320, 1920)] private int maxImageDimension = 800;

        [Tooltip("JPEG compression quality (1-100).")]
        [SerializeField, Range(40, 100)] private int jpegQuality = 82;

        [Tooltip("Rotate ARKit CPU images to match the current screen orientation so YOLO receives upright frames.")]
        [SerializeField] private bool alignCpuImageWithScreenOrientation = true;

        private Texture2D _reusableTexture;

        private void Awake()
        {
            if (targetCamera == null)
            {
                targetCamera = Camera.main;
            }

            if (arCameraManager == null && targetCamera != null)
            {
                arCameraManager = targetCamera.GetComponent<ARCameraManager>();
            }
        }

        private void OnDestroy()
        {
            if (_reusableTexture != null)
            {
                Destroy(_reusableTexture);
                _reusableTexture = null;
            }
        }

        /// <summary>
        /// Captures the current frame as JPEG bytes.
        /// Prefers <see cref="ARCameraManager.TryAcquireLatestCpuImage"/> on AR hardware,
        /// and falls back to rendering <see cref="targetCamera"/> when CPU image is unavailable (e.g. Editor).
        /// </summary>
        public bool TryCaptureJpegFrame(out byte[] jpegBytes, out Vector2Int imageSize, out string error)
        {
            if (arCameraManager != null && arCameraManager.TryAcquireLatestCpuImage(out XRCpuImage cpuImage))
            {
                using (cpuImage)
                {
                    return TryConvertCpuImageToJpeg(cpuImage, out jpegBytes, out imageSize, out error);
                }
            }

            if (targetCamera != null)
            {
                return TryCaptureFromRenderCamera(targetCamera, out jpegBytes, out imageSize, out error);
            }

            jpegBytes = null;
            imageSize = Vector2Int.zero;
            error = "No ARCameraManager CPU image or fallback Camera available.";
            return false;
        }

        private bool TryConvertCpuImageToJpeg(
            XRCpuImage cpuImage,
            out byte[] jpegBytes,
            out Vector2Int imageSize,
            out string error)
        {
            jpegBytes = null;
            imageSize = Vector2Int.zero;
            error = null;

            Vector2Int outputDimensions = ComputeScaledDimensions(cpuImage.width, cpuImage.height, maxImageDimension);

            var conversionParams = new XRCpuImage.ConversionParams
            {
                inputRect = new RectInt(0, 0, cpuImage.width, cpuImage.height),
                outputDimensions = outputDimensions,
                outputFormat = TextureFormat.RGBA32,
                transformation = XRCpuImage.Transformation.MirrorX
            };

            int dataSize = cpuImage.GetConvertedDataSize(conversionParams);
            var buffer = new NativeArray<byte>(dataSize, Allocator.Temp);

            try
            {
                cpuImage.Convert(conversionParams, buffer);

                EnsureTextureSize(outputDimensions.x, outputDimensions.y, TextureFormat.RGBA32);
                _reusableTexture.LoadRawTextureData(buffer);
                _reusableTexture.Apply(false, false);

                if (alignCpuImageWithScreenOrientation)
                {
                    RotateTextureToMatchScreenIfNeeded();
                }

                jpegBytes = _reusableTexture.EncodeToJPG(jpegQuality);
                imageSize = new Vector2Int(_reusableTexture.width, _reusableTexture.height);

                if (jpegBytes == null || jpegBytes.Length == 0)
                {
                    error = "JPEG encoding produced an empty buffer.";
                    return false;
                }

                return true;
            }
            catch (Exception ex)
            {
                error = $"Failed converting AR CPU image: {ex.Message}";
                return false;
            }
            finally
            {
                if (buffer.IsCreated)
                {
                    buffer.Dispose();
                }
            }
        }

        private bool TryCaptureFromRenderCamera(
            Camera cam,
            out byte[] jpegBytes,
            out Vector2Int imageSize,
            out string error)
        {
            jpegBytes = null;
            imageSize = Vector2Int.zero;
            error = null;

            int srcW = Mathf.Max(1, Screen.width);
            int srcH = Mathf.Max(1, Screen.height);
            Vector2Int dims = ComputeScaledDimensions(srcW, srcH, maxImageDimension);

            RenderTexture rt = RenderTexture.GetTemporary(dims.x, dims.y, 24, RenderTextureFormat.ARGB32);
            RenderTexture previousTarget = cam.targetTexture;
            RenderTexture previousActive = RenderTexture.active;

            try
            {
                cam.targetTexture = rt;
                cam.Render();

                RenderTexture.active = rt;
                EnsureTextureSize(dims.x, dims.y, TextureFormat.RGBA32);
                _reusableTexture.ReadPixels(new Rect(0, 0, dims.x, dims.y), 0, 0, false);
                _reusableTexture.Apply(false, false);

                jpegBytes = _reusableTexture.EncodeToJPG(jpegQuality);
                imageSize = dims;

                if (jpegBytes == null || jpegBytes.Length == 0)
                {
                    error = "Camera RenderTexture JPEG encoding returned empty bytes.";
                    return false;
                }

                return true;
            }
            catch (Exception ex)
            {
                error = $"Failed capturing camera render frame: {ex.Message}";
                return false;
            }
            finally
            {
                cam.targetTexture = previousTarget;
                RenderTexture.active = previousActive;
                RenderTexture.ReleaseTemporary(rt);
            }
        }

        private void RotateTextureToMatchScreenIfNeeded()
        {
            int cwSteps = GetClockwiseRotationStepsFromLandscapeLeft();
            if (cwSteps == 0)
            {
                return;
            }

            int srcW = _reusableTexture.width;
            int srcH = _reusableTexture.height;
            Color32[] src = _reusableTexture.GetPixels32();
            Color32[] dst = new Color32[src.Length];

            int dstW = srcW;
            int dstH = srcH;

            if (cwSteps == 1)
            {
                // 90 degrees clockwise (Portrait on iOS relative to LandscapeLeft sensor)
                dstW = srcH;
                dstH = srcW;
                for (int y = 0; y < srcH; y++)
                {
                    int rowOffset = y * srcW;
                    for (int x = 0; x < srcW; x++)
                    {
                        int nx = y;
                        int ny = srcW - 1 - x;
                        dst[ny * dstW + nx] = src[rowOffset + x];
                    }
                }
            }
            else if (cwSteps == 2)
            {
                // 180 degrees (LandscapeRight)
                for (int y = 0; y < srcH; y++)
                {
                    int rowOffset = y * srcW;
                    int ny = srcH - 1 - y;
                    for (int x = 0; x < srcW; x++)
                    {
                        int nx = srcW - 1 - x;
                        dst[ny * dstW + nx] = src[rowOffset + x];
                    }
                }
            }
            else if (cwSteps == 3)
            {
                // 90 degrees counter-clockwise (PortraitUpsideDown)
                dstW = srcH;
                dstH = srcW;
                for (int y = 0; y < srcH; y++)
                {
                    int rowOffset = y * srcW;
                    int nx = srcH - 1 - y;
                    for (int x = 0; x < srcW; x++)
                    {
                        int ny = x;
                        dst[ny * dstW + nx] = src[rowOffset + x];
                    }
                }
            }

            EnsureTextureSize(dstW, dstH, TextureFormat.RGBA32);
            _reusableTexture.SetPixels32(dst);
            _reusableTexture.Apply(false, false);
        }

        private static int GetClockwiseRotationStepsFromLandscapeLeft()
        {
#if UNITY_IOS && !UNITY_EDITOR
            switch (Screen.orientation)
            {
                case ScreenOrientation.Portrait:
                    return 1;
                case ScreenOrientation.LandscapeRight:
                    return 2;
                case ScreenOrientation.PortraitUpsideDown:
                    return 3;
                case ScreenOrientation.LandscapeLeft:
                    return 0;
                default:
                    return Screen.height >= Screen.width ? 1 : 0;
            }
#else
            return 0;
#endif
        }

        private void EnsureTextureSize(int width, int height, TextureFormat format)
        {
            if (_reusableTexture == null)
            {
                _reusableTexture = new Texture2D(width, height, format, false);
                return;
            }

            if (_reusableTexture.width != width || _reusableTexture.height != height || _reusableTexture.format != format)
            {
                _reusableTexture.Reinitialize(width, height, format, false);
            }
        }

        private static Vector2Int ComputeScaledDimensions(int width, int height, int maxDimension)
        {
            int maxSide = Mathf.Max(width, height);
            if (maxSide <= maxDimension)
            {
                return new Vector2Int(width, height);
            }

            float scale = (float)maxDimension / maxSide;
            int scaledW = Mathf.Max(16, Mathf.RoundToInt(width * scale));
            int scaledH = Mathf.Max(16, Mathf.RoundToInt(height * scale));
            return new Vector2Int(scaledW, scaledH);
        }
    }
}
