using System.Collections.Generic;
using EcoLens.Api;
using EcoLens.AR;
using EcoLens.CameraCapture;
using EcoLens.UI;
using UnityEngine;

namespace EcoLens.Core
{
    /// <summary>
    /// Coordinates the end-to-end EcoLens scan flow:
    /// Camera capture -> Flask POST /api/analyze -> UI feedback + condition refinement -> AR bin placement.
    /// </summary>
    public class ScanManager : MonoBehaviour
    {
        [Header("Module Dependencies")]
        [SerializeField] private CameraManager cameraManager;
        [SerializeField] private ApiClient apiClient;
        [SerializeField] private UIManager uiManager;
        [SerializeField] private ARManager arManager;

        private byte[] _lastCapturedJpeg;
        private bool _isAnalyzing;
        private List<WasteResult> _detections = new List<WasteResult>();
        private bool _hasPosition;

        private void OpenPicker()
        {
            if (!_isAnalyzing) uiManager.ShowItemPicker(_detections, SelectItem, _lastCapturedJpeg);
        }

        private void SelectItem(WasteResult item, bool detected)
        {
            _scan = item;
            _hasPosition = detected;
            arManager?.ClearPlacedBin();
            Present(item, false);
        }

        private void OnEnable()
        {
            if (uiManager != null)
            {
                uiManager.OnPickItem += OpenPicker;
                uiManager.OnScanClicked += HandleScanClicked;
                uiManager.OnClearClicked += HandleClearClicked;
                uiManager.OnConditionSelected += HandleConditionSelected;
                uiManager.OnServerUrlSaved += HandleServerUrlSaved;
                uiManager.OnTestHealthClicked += HandleTestHealthClicked;
            }
        }

        private void OnDisable()
        {
            if (uiManager != null)
            {
                uiManager.OnPickItem -= OpenPicker;
                uiManager.OnScanClicked -= HandleScanClicked;
                uiManager.OnClearClicked -= HandleClearClicked;
                uiManager.OnConditionSelected -= HandleConditionSelected;
                uiManager.OnServerUrlSaved -= HandleServerUrlSaved;
                uiManager.OnTestHealthClicked -= HandleTestHealthClicked;
            }
        }

        private System.Collections.IEnumerator VerifyPreparation()
        {
            yield return new WaitForSecondsRealtime(2);
            var data = Resources.Load<TextAsset>("WasteCatalog");
            AnalyzeResponse catalog;
            string error;
            if (!ResponseParser.TryParseAnalyzeResponse(data.text, out catalog, out error))
                throw new System.Exception(error);
            var bottle = catalog.Results.Find(x => x.Object.Label == "bottle");
            bottle.Object.BboxNormalized = new List<float> { .3f, .3f, .7f, .7f };
            _detections = new List<WasteResult>{ bottle,catalog.Results.Find(x=>x.Object.Label=="cup"),catalog.Results.Find(x=>x.Object.Label=="book") };
            SelectItem(bottle, true);
            yield return null;
            uiManager.TestSwitch(1);
            Debug.Log("EcoTest switch="+(_scan==_detections[1]));
            yield return null;
            uiManager.TestSwitch(0);
            Debug.Log("EcoTest return="+(_scan==bottle));
            HandleConditionSelected("empty");
            yield return null;
            var steps = uiManager.PreparationButtons();
            Debug.Log("EcoTest steps=" + steps.Count);
            if (steps.Count != bottle.Recommendation.Choices["empty"].Steps.Count) yield break;
            foreach (var button in steps)
            {
                if (FindFirstObjectByType<BinMarkerVisual>() != null) yield break;
                button.onClick.Invoke();
                yield return null;
            }
            yield return new WaitForSecondsRealtime(.6f);
            var marker = FindFirstObjectByType<BinMarkerVisual>();
            if (marker == null) yield break;
            var arrow = marker.transform.Find("LabelBillboard/Drop arrow");
            if (arrow == null) yield break;
            float startY = arrow.localPosition.y;
            yield return new WaitForSecondsRealtime(.25f);
            Debug.Log("EcoTest marker visible, arrow moving=" + (startY != arrow.localPosition.y));
            steps[0].onClick.Invoke();
            yield return null;
            Debug.Log("EcoTest undo cleared=" + (FindFirstObjectByType<BinMarkerVisual>() == null));
            HandleClearClicked();
        }

        private void Start()
        {
            if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-EcoLensTestPreparation") >= 0)
                StartCoroutine(VerifyPreparation());
            if (uiManager != null && apiClient != null)
            {
                uiManager.SetServerUrlDisplay(apiClient.BaseUrl, apiClient.DefaultLocation);
                HandleTestHealthClicked();
            }
        }

        private void HandleScanClicked()
        {
            if (_isAnalyzing)
            {
                return;
            }

            if (cameraManager == null || apiClient == null || uiManager == null)
            {
                Debug.LogError("[ScanManager] Missing required component references.");
                return;
            }

            _scan = null;
            _detections.Clear();
            _hasPosition = false;
            arManager?.ClearPlacedBin();
            uiManager.ShowIdleState();
            if (!cameraManager.TryCaptureJpegFrame(out byte[] jpegBytes, out _, out string captureError))
            {
                uiManager.ShowError($"Camera capture failed: {captureError}");
                return;
            }

            _lastCapturedJpeg = jpegBytes;
            SubmitAnalysis(_lastCapturedJpeg, condition: null, preserveExistingAnchor: false);
        }

        private WasteResult _scan;
        private string _location;

        private void HandleConditionSelected(string condition)
        {
            if (_isAnalyzing || _scan == null)
            {
                return;
            }

            var choices = _scan?.Recommendation?.Choices;
            if (choices == null)
            {
                if (_hasPosition && _lastCapturedJpeg != null)
                    SubmitAnalysis(_lastCapturedJpeg, condition, preserveExistingAnchor: true);
                return;
            }
            if (condition == "change_condition")
            {
                Present(_scan, false);
                return;
            }
            if (!choices.TryGetValue(condition, out var plan)) return;
            var options = new System.Collections.Generic.List<string>(
                plan.NextConditions ?? _scan.AvailableConditions);
            if (plan.NextConditions != null) options.Add("change_condition");
            Present(new WasteResult {
                Object = _scan.Object, Condition = condition,
                AvailableConditions = options, Recommendation = plan
            }, true);
        }

        private void HandleClearClicked()
        {
            if (_isAnalyzing)
            {
                return;
            }

            _scan = null;
            _detections.Clear();
            _hasPosition = false;
            _lastCapturedJpeg = null;
            arManager?.ClearPlacedBin();
            uiManager?.ShowIdleState();
        }

        private void HandleServerUrlSaved(string newUrl)
        {
            if (apiClient == null || uiManager == null) return;

            apiClient.SetBaseUrl(newUrl);
            uiManager.SetServerUrlDisplay(apiClient.BaseUrl, apiClient.DefaultLocation);
            HandleTestHealthClicked();
        }

        private void HandleTestHealthClicked()
        {
            if (apiClient == null || uiManager == null) return;

            uiManager.SetHealthStatus(true, $"Checking {apiClient.BaseUrl}/health...");
            apiClient.CheckHealth((healthy, message) =>
            {
                uiManager.SetHealthStatus(healthy, message);
            });
        }

        private void SubmitAnalysis(byte[] jpegBytes, string condition, bool preserveExistingAnchor)
        {
            _isAnalyzing = true;
            string loadingLabel = string.IsNullOrWhiteSpace(condition)
                ? "Analyzing waste item..."
                : $"Updating rule for '{ResponseParser.FormatDisplayLabel(condition)}'...";
            uiManager.SetLoading(true, loadingLabel);

            apiClient.AnalyzeImage(
                jpegBytes,
                condition,
                apiClient.DefaultLocation,
                response =>
                {
                    _isAnalyzing = false;
                    HandleAnalyzeSuccess(response, preserveExistingAnchor);
                },
                error =>
                {
                    _isAnalyzing = false;
                    uiManager.ShowError($"{error}\nCheck Flask server at {apiClient.BaseUrl} and local Wi-Fi.");
                });
        }

        private void HandleAnalyzeSuccess(AnalyzeResponse response, bool preserveExistingAnchor)
        {
            _detections = response.Results ?? new List<WasteResult>();
            WasteResult primary = ResponseParser.GetPrimaryResult(response);
            if (primary == null)
            {
                arManager?.ClearPlacedBin();
                uiManager.ShowError("No clear match. Center one item in good light and scan again from another angle.");
                return;
            }

            _location = response.Location;
            if (!preserveExistingAnchor && _detections.Count > 1)
            {
                uiManager.SetLoading(false);
                uiManager.ShowItemPicker(_detections, SelectItem, _lastCapturedJpeg);
                return;
            }
            _scan = primary;
            _hasPosition = true;
            Present(primary, preserveExistingAnchor);
        }

        private void Present(WasteResult result, bool preserve)
        {
            arManager?.ClearPlacedBin();
            uiManager.ShowResult(result, _location, false, _hasPosition);
            uiManager.ConfigurePreparation(result, _hasPosition, complete =>
            {
                if (!complete)
                {
                    arManager?.ClearPlacedBin();
                    return;
                }
                if (_hasPosition && arManager != null)
                    arManager.ShowBinForResult(result, false);
            });
            if (_detections.Count > 1) uiManager.ShowDetectedCount(_detections.Count);
            uiManager.ItemRail(_detections,_scan,SelectItem);
        }
    }
}
