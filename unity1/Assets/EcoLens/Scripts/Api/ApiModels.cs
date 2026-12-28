using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using UnityEngine;

namespace EcoLens.Api
{
    /// <summary>
    /// Supported disposal bin identifiers returned by the EcoLens backend.
    /// </summary>
    public enum BinType
    {
        Unknown = 0,
        BlueDry,
        GreenWet,
        RedHazardous,
        GreyGeneral
    }

    [Serializable]
    public class AnalyzeResponse
    {
        [JsonProperty("success")]
        public bool Success { get; set; }

        [JsonProperty("location")]
        public string Location { get; set; }

        [JsonProperty("image_size")]
        public ImageSize ImageSize { get; set; }

        [JsonProperty("results")]
        public List<WasteResult> Results { get; set; } = new List<WasteResult>();

        [JsonProperty("error")]
        public string Error { get; set; }
    }

    [Serializable]
    public class AnalyzeErrorResponse
    {
        [JsonProperty("success")]
        public bool Success { get; set; }

        [JsonProperty("error")]
        public string Error { get; set; }
    }

    [Serializable]
    public class HealthResponse
    {
        [JsonProperty("status")]
        public string Status { get; set; }
    }

    [Serializable]
    public class ImageSize
    {
        [JsonProperty("width")]
        public int Width { get; set; }

        [JsonProperty("height")]
        public int Height { get; set; }
    }

    [Serializable]
    public class WasteResult
    {
        [JsonProperty("object")]
        public DetectedObject Object { get; set; }

        [JsonProperty("condition")]
        public string Condition { get; set; }

        [JsonProperty("available_conditions")]
        public List<string> AvailableConditions { get; set; } = new List<string>();

        [JsonProperty("recommendation")]
        public WasteRecommendation Recommendation { get; set; }
    }

    [Serializable]
    public class DetectedObject
    {
        [JsonProperty("label")]
        public string Label { get; set; }

        [JsonProperty("confidence")]
        public float Confidence { get; set; }

        [JsonProperty("bbox")]
        public List<float> Bbox { get; set; } = new List<float>();

        [JsonProperty("bbox_normalized")]
        public List<float> BboxNormalized { get; set; } = new List<float>();
    }

    [Serializable]
    public class WasteRecommendation
    {
        [JsonProperty("category")]
        public string Category { get; set; }

        [JsonProperty("action")]
        public string Action { get; set; }

        [JsonProperty("bin_type")]
        public string BinType { get; set; }

        [JsonProperty("choices")]
        public Dictionary<string, WasteRecommendation> Choices { get; set; }

        [JsonProperty("next_conditions")]
        public List<string> NextConditions { get; set; }

        [JsonProperty("steps")]
        public List<string> Steps { get; set; }

        [JsonProperty("destination")]
        public string Destination { get; set; }

        [JsonProperty("instruction")]
        public string Instruction { get; set; }

        [JsonProperty("warning")]
        public string Warning { get; set; }
    }

    /// <summary>
    /// Display metadata (colors and human-readable titles) for each EcoLens bin type.
    /// </summary>
    public static class BinMetadata
    {
        public static Color GetColor(BinType binType)
        {
            switch (binType)
            {
                case BinType.BlueDry:
                    return new Color(0.14f, 0.48f, 0.92f, 1f);
                case BinType.GreenWet:
                    return new Color(0.16f, 0.70f, 0.36f, 1f);
                case BinType.RedHazardous:
                    return new Color(0.88f, 0.22f, 0.22f, 1f);
                case BinType.GreyGeneral:
                    return new Color(0.45f, 0.49f, 0.54f, 1f);
                default:
                    return new Color(0.86f, 0.58f, 0.14f, 1f);
            }
        }

        public static string GetDisplayTitle(BinType binType)
        {
            switch (binType)
            {
                case BinType.BlueDry:
                    return "Blue Bin (Dry Waste)";
                case BinType.GreenWet:
                    return "Green Bin (Wet / Organic)";
                case BinType.RedHazardous:
                    return "Separate collection - see instructions";
                case BinType.GreyGeneral:
                    return "Grey Bin (General Waste)";
                default:
                    return "Manual Check Needed";
            }
        }
    }
}
