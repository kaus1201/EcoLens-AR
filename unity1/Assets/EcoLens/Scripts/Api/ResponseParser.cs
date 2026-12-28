using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using UnityEngine;

namespace EcoLens.Api
{
    /// <summary>
    /// Parses and normalizes EcoLens Flask API JSON payloads and bounding boxes.
    /// </summary>
    public static class ResponseParser
    {
        /// <summary>
        /// Attempts to parse a 200 OK JSON body from <c>POST /api/analyze</c>.
        /// </summary>
        public static bool TryParseAnalyzeResponse(string json, out AnalyzeResponse response, out string error)
        {
            response = null;
            error = null;

            if (string.IsNullOrWhiteSpace(json))
            {
                error = "Empty response from server.";
                return false;
            }

            try
            {
                response = JsonConvert.DeserializeObject<AnalyzeResponse>(json);
                if (response == null)
                {
                    error = "Could not deserialize server response.";
                    return false;
                }

                if (!response.Success)
                {
                    error = string.IsNullOrWhiteSpace(response.Error)
                        ? "Server returned success=false."
                        : response.Error;
                    return false;
                }

                response.Results ??= new List<WasteResult>();
                return true;
            }
            catch (Exception ex)
            {
                error = $"Malformed JSON response: {ex.Message}";
                return false;
            }
        }

        /// <summary>
        /// Attempts to extract a backend error message from an HTTP 4xx/5xx JSON body.
        /// </summary>
        public static string ExtractErrorMessage(string json, string fallback)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                return fallback;
            }

            try
            {
                var err = JsonConvert.DeserializeObject<AnalyzeErrorResponse>(json);
                if (err != null && !string.IsNullOrWhiteSpace(err.Error))
                {
                    return err.Error;
                }
            }
            catch
            {
                // Ignore non-JSON error bodies and return fallback below.
            }

            return fallback;
        }

        /// <summary>
        /// Maps the backend <c>bin_type</c> string to <see cref="BinType"/>.
        /// </summary>
        public static BinType ParseBinType(string rawBinType)
        {
            if (string.IsNullOrWhiteSpace(rawBinType))
            {
                return BinType.Unknown;
            }

            switch (rawBinType.Trim().ToLowerInvariant())
            {
                case "blue_dry":
                    return BinType.BlueDry;
                case "green_wet":
                    return BinType.GreenWet;
                case "red_hazardous":
                    return BinType.RedHazardous;
                case "grey_general":
                    return BinType.GreyGeneral;
                default:
                    return BinType.Unknown;
            }
        }

        /// <summary>
        /// Returns the highest-confidence valid detection from <paramref name="response"/>, or null.
        /// </summary>
        public static WasteResult GetPrimaryResult(AnalyzeResponse response)
        {
            if (response?.Results == null || response.Results.Count == 0)
            {
                return null;
            }

            WasteResult best = null;
            float bestConfidence = -1f;

            foreach (var result in response.Results)
            {
                if (result == null) continue;
                float conf = result.Object != null ? result.Object.Confidence : 0f;
                if (best == null || conf > bestConfidence)
                {
                    best = result;
                    bestConfidence = conf;
                }
            }

            return best;
        }

        /// <summary>
        /// Converts backend <c>bbox_normalized</c> ([x1, y1, x2, y2] with top-left y=0 origin)
        /// into a Unity viewport coordinate (bottom-left y=0 origin, clamped to [0, 1]).
        /// </summary>
        public static Vector2 BboxNormalizedToUnityViewportCenter(IReadOnlyList<float> bboxNormalized)
        {
            if (bboxNormalized == null || bboxNormalized.Count < 4)
            {
                return new Vector2(0.5f, 0.5f);
            }

            float x1 = Mathf.Clamp01(bboxNormalized[0]);
            float y1 = Mathf.Clamp01(bboxNormalized[1]);
            float x2 = Mathf.Clamp01(bboxNormalized[2]);
            float y2 = Mathf.Clamp01(bboxNormalized[3]);

            float centerX = (x1 + x2) * 0.5f;
            float topLeftCenterY = (y1 + y2) * 0.5f;
            float unityBottomLeftY = Mathf.Clamp01(1f - topLeftCenterY);

            return new Vector2(centerX, unityBottomLeftY);
        }

        /// <summary>
        /// Formats snake_case backend tokens (e.g. <c>banana_peel</c>) for UI display.
        /// </summary>
        public static string FormatDisplayLabel(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                return "Unknown";
            }

            var parts = raw.Trim().Split('_');
            for (int i = 0; i < parts.Length; i++)
            {
                if (parts[i].Length == 0) continue;
                parts[i] = char.ToUpperInvariant(parts[i][0]) + parts[i].Substring(1).ToLowerInvariant();
            }

            return string.Join(" ", parts);
        }
    }
}
