using System.Collections.Generic;
using EcoLens.Api;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace EcoLens.AR
{
    /// <summary>
    /// Places and updates 3D bin prefabs in AR space based on backend detections and <see cref="BinType"/>.
    /// </summary>
    public class ARManager : MonoBehaviour
    {
        private static readonly List<ARRaycastHit> RaycastHits = new List<ARRaycastHit>();

        [Header("AR Dependencies")]
        [SerializeField] private ARRaycastManager arRaycastManager;
        [SerializeField] private Camera arCamera;

        [Header("Bin Prefabs by bin_type")]
        [SerializeField] private GameObject blueDryPrefab;
        [SerializeField] private GameObject greenWetPrefab;
        [SerializeField] private GameObject redHazardousPrefab;
        [SerializeField] private GameObject greyGeneralPrefab;
        [SerializeField] private GameObject unknownPrefab;

        [Header("Placement Settings")]
        [Tooltip("Minimum placement distance in meters so close tabletop scans don't fill the screen.")]
        [SerializeField] private float minPlacementDistance = 0.55f;

        [Tooltip("Fallback distance in meters along camera ray when no AR surface/feature point hit is available yet.")]
        [SerializeField] private float fallbackPlacementDistance = 1.05f;

        private GameObject _activeBinInstance;
        private Vector3 _lastPlacedPosition;
        private Quaternion _lastPlacedRotation = Quaternion.identity;
        private bool _hasActivePlacement;

        public bool LastPlacementUsedARSurface { get; private set; }

        private void Awake()
        {
            if (arCamera == null)
            {
                arCamera = Camera.main;
            }

            if (arRaycastManager == null)
            {
                arRaycastManager = FindAnyObjectByType<ARRaycastManager>();
            }
        }

        /// <summary>
        /// Spawns or swaps the 3D AR bin corresponding to <paramref name="result"/>.
        /// </summary>
        public bool ShowBinForResult(WasteResult result, bool preserveExistingAnchor = false)
        {
            if (result == null)
            {
                return false;
            }

            BinType binType = ResponseParser.ParseBinType(result.Recommendation?.BinType);
            GameObject prefab = GetPrefabForBinType(binType);
            if (prefab == null)
            {
                Debug.LogWarning($"[ARManager] Missing bin prefab for {binType}.");
                return false;
            }

            if (!preserveExistingAnchor || !_hasActivePlacement)
            {
                ComputePlacementPose(result, out _lastPlacedPosition, out _lastPlacedRotation);
                _hasActivePlacement = true;
            }

            ClearInstanceOnly();
            _activeBinInstance = Instantiate(prefab, _lastPlacedPosition, _lastPlacedRotation);

            if (arCamera != null)
            {
                float dist = Vector3.Distance(arCamera.transform.position, _lastPlacedPosition);
                float scale = Mathf.Clamp(dist / 0.85f, 0.55f, 1.45f);
                _activeBinInstance.transform.localScale = Vector3.one * scale;
            }

            var visual = _activeBinInstance.GetComponent<BinMarkerVisual>();
            if (visual != null)
            {
                string objectLabel = ResponseParser.FormatDisplayLabel(result.Object?.Label);
                string binTitle = BinMetadata.GetDisplayTitle(binType);
                string subtitle = string.IsNullOrWhiteSpace(result.Condition)
                    ? objectLabel
                    : $"{objectLabel} · {ResponseParser.FormatDisplayLabel(result.Condition)}";

                visual.Configure(binTitle, subtitle, BinMetadata.GetColor(binType));
            }

            return true;
        }

        /// <summary>
        /// Removes the active AR bin and resets the current anchor position.
        /// </summary>
        public void ClearPlacedBin()
        {
            ClearInstanceOnly();
            _hasActivePlacement = false;
            LastPlacementUsedARSurface = false;
        }

        private void ClearInstanceOnly()
        {
            if (_activeBinInstance != null)
            {
                Destroy(_activeBinInstance);
                _activeBinInstance = null;
            }
        }

        private void ComputePlacementPose(WasteResult result, out Vector3 position, out Quaternion rotation)
        {
            Vector2 viewport = ResponseParser.BboxNormalizedToUnityViewportCenter(result.Object?.BboxNormalized);
            Vector2 screenPoint = new Vector2(viewport.x * Screen.width, viewport.y * Screen.height);

            if (arRaycastManager != null &&
                arRaycastManager.Raycast(screenPoint, RaycastHits, TrackableType.PlaneWithinPolygon | TrackableType.FeaturePoint))
            {
                Pose hitPose = RaycastHits[0].pose;
                position = ClampMinimumCameraDistance(hitPose.position);
                rotation = ComputeUprightFacingCameraRotation(position);
                LastPlacementUsedARSurface = true;
                return;
            }

            LastPlacementUsedARSurface = false;

            if (arCamera != null)
            {
                Ray ray = arCamera.ViewportPointToRay(new Vector3(viewport.x, viewport.y, 0f));
                position = ray.GetPoint(fallbackPlacementDistance);
                rotation = ComputeUprightFacingCameraRotation(position);
                return;
            }

            position = new Vector3(0f, 0f, fallbackPlacementDistance);
            rotation = Quaternion.identity;
        }

        private Vector3 ClampMinimumCameraDistance(Vector3 targetPos)
        {
            if (arCamera == null)
            {
                return targetPos;
            }

            Vector3 camPos = arCamera.transform.position;
            Vector3 offset = targetPos - camPos;
            float dist = offset.magnitude;
            if (dist < minPlacementDistance && dist > 0.001f)
            {
                return camPos + offset.normalized * minPlacementDistance;
            }

            return targetPos;
        }

        private Quaternion ComputeUprightFacingCameraRotation(Vector3 worldPos)
        {
            if (arCamera == null)
            {
                return Quaternion.identity;
            }

            Vector3 screenUp = GetCameraScreenUp();
            Vector3 upAxis = Mathf.Abs(Vector3.Dot(screenUp, Vector3.up)) >= 0.25f
                ? Vector3.up
                : screenUp;

            Vector3 toTarget = worldPos - arCamera.transform.position;
            Vector3 horizontalForward = Vector3.ProjectOnPlane(toTarget, upAxis);
            if (horizontalForward.sqrMagnitude < 0.0001f)
            {
                horizontalForward = Vector3.ProjectOnPlane(arCamera.transform.forward, upAxis);
            }

            if (horizontalForward.sqrMagnitude < 0.0001f)
            {
                return Quaternion.identity;
            }

            return Quaternion.LookRotation(horizontalForward.normalized, upAxis);
        }

        private Vector3 GetCameraScreenUp()
        {
            if (arCamera == null)
            {
                return Vector3.up;
            }

            Vector3 pTop = arCamera.ViewportToWorldPoint(new Vector3(0.5f, 1f, 1f));
            Vector3 pBot = arCamera.ViewportToWorldPoint(new Vector3(0.5f, 0f, 1f));
            Vector3 dir = pTop - pBot;
            return dir.sqrMagnitude > 0.0001f ? dir.normalized : Vector3.up;
        }

        private GameObject GetPrefabForBinType(BinType binType)
        {
            switch (binType)
            {
                case BinType.BlueDry:
                    return blueDryPrefab != null ? blueDryPrefab : unknownPrefab;
                case BinType.GreenWet:
                    return greenWetPrefab != null ? greenWetPrefab : unknownPrefab;
                case BinType.RedHazardous:
                    return redHazardousPrefab != null ? redHazardousPrefab : unknownPrefab;
                case BinType.GreyGeneral:
                    return greyGeneralPrefab != null ? greyGeneralPrefab : unknownPrefab;
                default:
                    return unknownPrefab != null ? unknownPrefab : blueDryPrefab;
            }
        }
    }
}
