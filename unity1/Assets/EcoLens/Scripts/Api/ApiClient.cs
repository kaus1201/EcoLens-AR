using System;
using System.Collections;
using System.Collections.Generic;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.Networking;

namespace EcoLens.Api
{
    /// <summary>
    /// HTTP client communicating with the EcoLens Flask backend over local Wi-Fi.
    /// </summary>
    public class ApiClient : MonoBehaviour
    {
        private const string ServerUrlPrefKey = "EcoLens_ServerBaseUrl";

        [Header("Backend Configuration")]
        [Tooltip("Base URL of the Flask backend (e.g., http://192.168.1.42:5001). Saved in PlayerPrefs when updated at runtime.")]
        [SerializeField] private string defaultBaseUrl = "http://localhost:5001";

        [Tooltip("Default municipal waste rules context sent as 'location' in POST /api/analyze.")]
        [SerializeField] private string defaultLocation = "bengaluru";

        [Tooltip("Request timeout in seconds.")]
        [SerializeField] private int timeoutSeconds = 15;

        public string BaseUrl { get; private set; }
        public string DefaultLocation => defaultLocation;

        private void Awake()
        {
            string savedUrl = PlayerPrefs.GetString(ServerUrlPrefKey, string.Empty);
            BaseUrl = NormalizeBaseUrl(string.IsNullOrWhiteSpace(savedUrl) ? defaultBaseUrl : savedUrl);
        }

        /// <summary>
        /// Updates and persists the backend base URL used for subsequent requests.
        /// </summary>
        public void SetBaseUrl(string newBaseUrl)
        {
            string normalized = NormalizeBaseUrl(newBaseUrl);
            if (string.IsNullOrEmpty(normalized))
            {
                return;
            }

            BaseUrl = normalized;
            PlayerPrefs.SetString(ServerUrlPrefKey, normalized);
            PlayerPrefs.Save();
        }

        /// <summary>
        /// Resets any runtime-overridden URL back to the Inspector default.
        /// </summary>
        public void ResetBaseUrlToDefault()
        {
            PlayerPrefs.DeleteKey(ServerUrlPrefKey);
            PlayerPrefs.Save();
            BaseUrl = NormalizeBaseUrl(defaultBaseUrl);
        }

        /// <summary>
        /// Checks <c>GET /health</c> to verify connectivity to the Flask backend.
        /// </summary>
        public Coroutine CheckHealth(Action<bool, string> onComplete)
        {
            return StartCoroutine(CheckHealthCoroutine(onComplete));
        }

        /// <summary>
        /// Uploads a JPEG frame to <c>POST /api/analyze</c> as <c>multipart/form-data</c>.
        /// </summary>
        public Coroutine AnalyzeImage(
            byte[] jpegBytes,
            string condition,
            string location,
            Action<AnalyzeResponse> onSuccess,
            Action<string> onError)
        {
            return StartCoroutine(AnalyzeImageCoroutine(jpegBytes, condition, location, onSuccess, onError));
        }

        private IEnumerator CheckHealthCoroutine(Action<bool, string> onComplete)
        {
            string url = $"{BaseUrl}/health";
            using (var request = UnityWebRequest.Get(url))
            {
                request.timeout = Mathf.Min(timeoutSeconds, 8);
                yield return request.SendWebRequest();

                if (request.result != UnityWebRequest.Result.Success)
                {
                    onComplete?.Invoke(false, $"Cannot reach {url}: {request.error}");
                    yield break;
                }

                string body = request.downloadHandler?.text;
                try
                {
                    var health = JsonConvert.DeserializeObject<HealthResponse>(body);
                    bool ok = health != null && string.Equals(health.Status, "ok", StringComparison.OrdinalIgnoreCase);
                    onComplete?.Invoke(ok, ok ? $"Connected to {BaseUrl}" : $"Unexpected health response: {body}");
                }
                catch (Exception ex)
                {
                    onComplete?.Invoke(false, $"Invalid health JSON: {ex.Message}");
                }
            }
        }

        private IEnumerator AnalyzeImageCoroutine(
            byte[] jpegBytes,
            string condition,
            string location,
            Action<AnalyzeResponse> onSuccess,
            Action<string> onError)
        {
            if (jpegBytes == null || jpegBytes.Length == 0)
            {
                onError?.Invoke("No camera image bytes to analyze.");
                yield break;
            }

            var formSections = new List<IMultipartFormSection>
            {
                new MultipartFormFileSection("image", jpegBytes, "frame.jpg", "image/jpeg")
            };

            if (!string.IsNullOrWhiteSpace(condition))
            {
                formSections.Add(new MultipartFormDataSection("condition", condition.Trim()));
            }

            string effectiveLocation = string.IsNullOrWhiteSpace(location) ? defaultLocation : location.Trim();
            if (!string.IsNullOrWhiteSpace(effectiveLocation))
            {
                formSections.Add(new MultipartFormDataSection("location", effectiveLocation));
            }

            string url = $"{BaseUrl}/api/analyze";
            using (var request = UnityWebRequest.Post(url, formSections))
            {
                request.timeout = timeoutSeconds;
                yield return request.SendWebRequest();

                string body = request.downloadHandler?.text;

                if (request.result != UnityWebRequest.Result.Success)
                {
                    string fallback = request.result == UnityWebRequest.Result.ConnectionError
                        ? $"Network error connecting to {url}: {request.error}"
                        : $"Server error ({request.responseCode}): {request.error}";
                    onError?.Invoke(ResponseParser.ExtractErrorMessage(body, fallback));
                    yield break;
                }

                if (ResponseParser.TryParseAnalyzeResponse(body, out var parsed, out var parseError))
                {
                    onSuccess?.Invoke(parsed);
                }
                else
                {
                    onError?.Invoke(parseError);
                }
            }
        }

        private static string NormalizeBaseUrl(string url)
        {
            if (string.IsNullOrWhiteSpace(url))
            {
                return string.Empty;
            }

            string trimmed = url.Trim().TrimEnd('/');
            if (!trimmed.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                !trimmed.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                trimmed = "http://" + trimmed;
            }

            return trimmed;
        }
    }
}
