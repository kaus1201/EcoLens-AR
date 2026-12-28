using System;
using System.Collections.Generic;
using EcoLens.Api;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace EcoLens.UI
{
    /// <summary>
    /// Manages the EcoLens mobile HUD: scan button, loading/error states,
    /// server URL settings, disposal recommendation card, and interactive condition chips.
    /// </summary>
    public partial class UIManager : MonoBehaviour
    {
        private static readonly Color ChipActiveBg = new Color(0.13f, 0.58f, 0.45f, 1f);
        private static readonly Color ChipInactiveBg = new Color(0.20f, 0.23f, 0.28f, 0.95f);

        [Header("Top Bar & Server Settings")]
        [SerializeField] private TMP_Text locationText;
        [SerializeField] private Button settingsToggleButton;
        [SerializeField] private GameObject settingsPanel;
        [SerializeField] private TMP_InputField serverUrlInput;
        [SerializeField] private Button saveServerUrlButton;
        [SerializeField] private Button testHealthButton;
        [SerializeField] private TMP_Text healthStatusText;

        [Header("Scan Controls & Status")]
        [SerializeField] private GameObject reticleOverlay;
        [SerializeField] private Button scanButton;
        [SerializeField] private TMP_Text scanButtonLabel;
        [SerializeField] private Button clearButton;
        [SerializeField] private GameObject loadingBanner;
        [SerializeField] private TMP_Text loadingBannerText;

        [Header("Error / Info Banner")]
        [SerializeField] private GameObject errorBanner;
        [SerializeField] private TMP_Text errorBannerText;
        [SerializeField] private Button dismissErrorButton;

        [Header("Result Card")]
        [SerializeField] private GameObject resultCard;
        [SerializeField] private Image binBadgeBackground;
        [SerializeField] private TMP_Text binBadgeText;
        [SerializeField] private TMP_Text objectTitleText;
        [SerializeField] private TMP_Text conditionSummaryText;
        [SerializeField] private TMP_Text instructionText;
        [SerializeField] private GameObject warningContainer;
        [SerializeField] private TMP_Text warningText;
        [SerializeField] private TMP_Text arPlacementHintText;

        [Header("Condition Chips")]
        [SerializeField] private GameObject conditionSection;
        [SerializeField] private Transform conditionChipsContainer;
        [SerializeField] private Button conditionChipTemplate;

        private readonly List<Button> _spawnedChips = new List<Button>();

        public event Action OnScanClicked;
        public event Action OnClearClicked;
        public event Action<string> OnConditionSelected;
        public event Action<string> OnServerUrlSaved;
        public event Action OnTestHealthClicked;

        private ScrollRect _guideScroll;
        private GridLayoutGroup _grid;

        // Build around existing serialized controls, including already-generated scenes.
        private void PrepareGuide()
        {
            if (_guideScroll != null || resultCard == null || conditionChipsContainer == null) return;
            var card = (RectTransform)resultCard.transform;
            var parent = (RectTransform)card.parent;
            var view = new GameObject("GuideViewport", typeof(RectTransform), typeof(Image),
                typeof(RectMask2D), typeof(ScrollRect));
            var rect = (RectTransform)view.transform;
            rect.SetParent(parent, false);
            rect.SetSiblingIndex(card.GetSiblingIndex());
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = new Vector2(1f, 0.65f);
            rect.offsetMin = new Vector2(24, 162);
            rect.offsetMax = new Vector2(-24, 0);
            var hitArea = view.GetComponent<Image>();
            hitArea.color = Color.clear;
            hitArea.raycastTarget = false;
            card.SetParent(rect, false);
            card.anchorMin = new Vector2(0, 1);
            card.anchorMax = Vector2.one;
            card.pivot = new Vector2(0.5f, 1);
            card.sizeDelta = Vector2.zero;
            card.anchoredPosition = Vector2.zero;
            _guideScroll = view.GetComponent<ScrollRect>();
            _guideScroll.viewport = rect;
            _guideScroll.content = card;
            _guideScroll.horizontal = false;
            _guideScroll.movementType = ScrollRect.MovementType.Clamped;
            _guideScroll.scrollSensitivity = 32;
            card.GetComponent<Image>().raycastTarget = true;
            card.GetComponent<VerticalLayoutGroup>().childControlHeight = true;
            var old = conditionChipsContainer;
            old.gameObject.SetActive(false);
            var grid = new GameObject("GuideChoices", typeof(RectTransform), typeof(GridLayoutGroup));
            conditionChipsContainer = grid.transform;
            grid.transform.SetParent(old.parent, false);
            _grid = grid.GetComponent<GridLayoutGroup>();
            _grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            _grid.constraintCount = 2;
            _grid.spacing = new Vector2(12, 10);
            var section = conditionSection.GetComponent<VerticalLayoutGroup>();
            section.childControlHeight = true;
            section.childForceExpandHeight = false;
            conditionSection.GetComponent<LayoutElement>().enabled = false;
            var header = conditionSection.GetComponentInChildren<TMP_Text>(true);
            if (header != null) header.text = "Choose a condition";
        }

        private void Awake()
        {
            if (scanButton != null)
                scanButton.onClick.AddListener(() => OnScanClicked?.Invoke());

            if (clearButton != null)
                clearButton.onClick.AddListener(() => OnClearClicked?.Invoke());

            if (settingsToggleButton != null)
                settingsToggleButton.onClick.AddListener(ToggleSettingsPanel);

            if (saveServerUrlButton != null)
                saveServerUrlButton.onClick.AddListener(HandleSaveServerUrl);

            if (testHealthButton != null)
                testHealthButton.onClick.AddListener(() => OnTestHealthClicked?.Invoke());

            if (dismissErrorButton != null)
                dismissErrorButton.onClick.AddListener(HideError);

            if (conditionChipTemplate != null)
                conditionChipTemplate.gameObject.SetActive(false);

            if (settingsPanel != null)
                settingsPanel.SetActive(false);

            PrepareItemButton();
            StyleHud();
            ShowIdleState();
        }

        public void SetServerUrlDisplay(string baseUrl, string location)
        {
            if (serverUrlInput != null)
            {
                serverUrlInput.text = baseUrl ?? string.Empty;
            }

            if (locationText != null && !string.IsNullOrWhiteSpace(location))
            {
                locationText.text = ResponseParser.FormatDisplayLabel(location);
            }
        }

        public void SetHealthStatus(bool healthy, string message)
        {
            if (healthStatusText == null) return;
            connection.text = message != null && message.StartsWith("Checking") ? "Checking" : healthy ? "Online" : "Offline";
            connection.color = healthy ? Mint : new Color(1,.72f,.4f);
            healthStatusText.text = message ?? string.Empty;
            healthStatusText.color = healthy
                ? new Color(0.35f, 0.90f, 0.55f, 1f)
                : new Color(0.98f, 0.45f, 0.45f, 1f);
        }

        public void ShowIdleState()
        {
            if (_pickButton != null) SetPickerButton(false);
            LayoutControls(false);
            SetLoading(false, null);
            HideError();

            if (resultCard != null) resultCard.SetActive(false);
            if (clearButton != null) clearButton.gameObject.SetActive(false);
            if (reticleOverlay != null) reticleOverlay.SetActive(true);
            if (scanButton != null) scanButton.interactable = true;
            if (scanButtonLabel != null) scanButtonLabel.text = "Scan Waste";
        }

        public void SetLoading(bool isLoading, string message = "Analyzing waste item...")
        {
            if (loadingBanner != null) loadingBanner.SetActive(isLoading);
            if (loadingBannerText != null && !string.IsNullOrEmpty(message))
                loadingBannerText.text = message;

            if (scanButton != null) scanButton.interactable = !isLoading;
            if (scanButtonLabel != null)
                scanButtonLabel.text = isLoading ? "Scanning..." : "Scan Waste";

            SetConditionChipsInteractable(!isLoading);
            if (_pickButton != null) _pickButton.interactable = !isLoading;
        }

        public void ShowError(string message)
        {
            SetLoading(false, null);
            scanButtonLabel.text="Try again";
            if (errorBanner != null) errorBanner.SetActive(true);
            if (errorBannerText != null)
            {
                errorBannerText.text = string.IsNullOrWhiteSpace(message)
                    ? "An unexpected error occurred."
                    : message;
            }
        }

        public void HideError()
        {
            if (errorBanner != null) errorBanner.SetActive(false);
        }

        public void ShowResult(WasteResult result, string location, bool placedOnSurface, bool isDetected = true)
        {
            SetLoading(false, null);
            HideError();

            if (result == null)
            {
                ShowIdleState();
                return;
            }

            if (locationText != null && !string.IsNullOrWhiteSpace(location))
                locationText.text = ResponseParser.FormatDisplayLabel(location);

            if (_pickButton != null) SetPickerButton(true);
            LayoutControls(true);
            PrepareGuide();
            Sheet();
            if (resultCard != null) resultCard.SetActive(true);
            StartCoroutine(Animate(t=>{ if(resultCard) resultCard.transform.localScale=Vector3.one*Mathf.Lerp(.96f,1,t); }));
            bool pending = result.Recommendation?.Action == "choose_condition";
            bool liquid = result.Recommendation?.NextConditions != null;
            if (clearButton != null) clearButton.gameObject.SetActive(true);
            if (reticleOverlay != null) reticleOverlay.SetActive(true);

            BinType binType = ResponseParser.ParseBinType(result.Recommendation?.BinType);
            Color binColor = BinMetadata.GetColor(binType);

            if (binBadgeBackground != null) binBadgeBackground.color = binColor;
            if (binBadgeText != null) binBadgeText.text = binType != BinType.Unknown
                ? BinMetadata.GetDisplayTitle(binType)
                : pending ? "Confirm the item and condition" : liquid ? "What liquid is present?" : "Follow the guidance below";

            if (objectTitleText != null)
            {
                string label = ResponseParser.FormatDisplayLabel(result.Object?.Label);
                // Model ranking scores are not calibrated probabilities.
                objectTitleText.text = isDetected ? $"Possible match: {label}" : label;
            }

            if (conditionSummaryText != null)
            {
                string cond = string.IsNullOrWhiteSpace(result.Condition)
                    ? "Default"
                    : ResponseParser.FormatDisplayLabel(result.Condition);
                string action = ResponseParser.FormatDisplayLabel(result.Recommendation?.Action);
                conditionSummaryText.text = pending ? "Select an option below" : $"{cond}  /  {action}";
            }

            if (instructionText != null)
            {
                instructionText.text = result.Recommendation?.Instruction ?? "No disposal instruction provided.";
            }

            string warning = result.Recommendation?.Warning;
            bool hasWarning = !string.IsNullOrWhiteSpace(warning);
            if (warningContainer != null) warningContainer.SetActive(hasWarning);
            if (warningText != null && hasWarning) warningText.text = $"Warning: {warning}";

            if (arPlacementHintText != null)
            {
                arPlacementHintText.text = !isDetected ? "Item selected manually" : binType == BinType.Unknown ? "Scroll for all options" : placedOnSurface
                    ? "AR bin locked to detected surface."
                    : "AR bin placed in view (move slowly over a table/floor to lock surfaces).";
            }

            RebuildConditionChips(result.AvailableConditions, result.Condition);
            if (_guideScroll != null)
            {
                Canvas.ForceUpdateCanvases();
                var card = (RectTransform)resultCard.transform;
                float width = Mathf.Max(100, card.rect.width - 56);
                _grid.cellSize = new Vector2((width - 12) / 2, 76);
                if (hasWarning) warningContainer.GetComponent<LayoutElement>().preferredHeight =
                    warningText.GetPreferredValues(warningText.text, width - 32, 0).y + 26;
                instructionText.GetComponent<LayoutElement>().preferredHeight =
                    instructionText.GetPreferredValues(instructionText.text, width, 0).y + 12;
                LayoutRebuilder.ForceRebuildLayoutImmediate(card);
                _guideScroll.StopMovement();
                _guideScroll.verticalNormalizedPosition = 1;
            }
        }

        internal List<Button> PreparationButtons()
        {
            var buttons = new List<Button>();
            foreach (var row in _preparationRows)
                if (row.TryGetComponent<Button>(out var button)) buttons.Add(button);
            return buttons;
        }

        private readonly List<GameObject> _preparationRows = new List<GameObject>();

        public void ConfigurePreparation(WasteResult result, bool detected, Action<bool> completion)
        {
            foreach (var row in _preparationRows)
            {
                row.SetActive(false);
                Destroy(row);
            }
            _preparationRows.Clear();
            var plan = result.Recommendation;
            if (plan == null || plan.Steps == null || plan.Steps.Count == 0 ||
                plan.Action == "choose_condition" || plan.NextConditions != null ||
                plan.Action == "get_advice" || plan.Action == "hazardous_drop_off" ||
                plan.Action == "special_collection")
            {
                if (arPlacementHintText != null) arPlacementHintText.text = "Follow the guidance above";
                return;
            }

            var card = (RectTransform)resultCard.transform;
            float width = Mathf.Max(100, card.rect.width - 56);
            instructionText.text = "Where: " + plan.Destination;
            instructionText.GetComponent<LayoutElement>().preferredHeight =
                instructionText.GetPreferredValues(instructionText.text, width, 0).y + 12;
            bool showMarker = detected && ResponseParser.ParseBinType(plan.BinType) != BinType.Unknown;
            int count = plan.Steps.Count;
            int done = 0;
            var hint = arPlacementHintText;
            hint.text = showMarker ? "Check each step to reveal the AR bin" : "Tap each step as you finish it";
            conditionSummaryText.text = $"Preparation   0 of {count}";
            var track = new GameObject("Preparation progress", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            track.transform.SetParent(card, false);
            track.transform.SetSiblingIndex(conditionSection.transform.GetSiblingIndex());
            track.GetComponent<LayoutElement>().preferredHeight = 10;
            track.GetComponent<Image>().color = ChipInactiveBg;
            var fill = new GameObject("Progress", typeof(RectTransform), typeof(Image));
            fill.transform.SetParent(track.transform, false);
            fill.GetComponent<Image>().color = new Color(.2f, .88f, .63f);
            var bar = (RectTransform)fill.transform;
            Place(bar, Vector2.zero, Vector2.up);
            _preparationRows.Add(track);

            for (int i = 0; i < count; i++)
            {
                string step = plan.Steps[i];
                bool checkedOff = false;
                var button = Instantiate(conditionChipTemplate, card);
                button.gameObject.SetActive(true);
                button.transform.SetSiblingIndex(conditionSection.transform.GetSiblingIndex());
                _preparationRows.Add(button.gameObject);
                var label = button.GetComponentInChildren<TMP_Text>(true);
                label.alignment = TextAlignmentOptions.MidlineLeft;
                label.fontSize = 26;
                label.enableAutoSizing = false;
                label.margin = new Vector4(78, 6, 18, 6);
                label.text = step;
                var dot=CheckIcon(button.transform);
                var size = button.GetComponent<LayoutElement>() ?? button.gameObject.AddComponent<LayoutElement>();
                size.preferredHeight = Mathf.Max(82, label.GetPreferredValues(step, width - 132, 0).y + 40);
                var image = button.GetComponent<Image>();
                image.color = ChipInactiveBg;
                button.onClick = new Button.ButtonClickedEvent();
                button.onClick.AddListener(() =>
                {
                    checkedOff = !checkedOff;
                    done += checkedOff ? 1 : -1;
                    image.color = checkedOff ? ChipActiveBg : ChipInactiveBg;
                    SetTick(dot,checkedOff);
                    StartCoroutine(Animate(t=>{ if(dot) dot.localScale=Vector3.one*(1+.18f*Mathf.Sin(t*Mathf.PI)); }));
                    ProgressTo(bar,(float)done/count);
                    bool complete = done == count;
                    conditionSummaryText.text = complete ? "Preparation complete" : $"Preparation   {done} of {count}";
                    if (complete) Handheld.Vibrate();
                    if (showMarker)
                    {
                        // Keep the center of the camera clear for the bin. The
                        // user can still scroll down to undo a step or change condition.
                        ResizeSheet(complete ? .34f : .65f);
                        if (complete)
                        {
                            _guideScroll.StopMovement();
                            _guideScroll.verticalNormalizedPosition = 1;
                            conditionSummaryText.text = "Ready for disposal";
                        }
                    }
                    hint.text = complete ? "Steps confirmed" : "Tap each step as you finish it";
                    completion(complete && showMarker);
                });
            }
            LayoutRebuilder.ForceRebuildLayoutImmediate(card);
            _guideScroll.verticalNormalizedPosition = 1;
        }

        private void RebuildConditionChips(List<string> availableConditions, string activeCondition)
        {
            ClearConditionChips();

            bool hasChips = availableConditions != null && availableConditions.Count > 0;
            if (conditionSection != null) conditionSection.SetActive(hasChips);

            if (!hasChips || conditionChipTemplate == null || conditionChipsContainer == null)
            {
                return;
            }

            foreach (string rawCondition in availableConditions)
            {
                if (string.IsNullOrWhiteSpace(rawCondition)) continue;
                string capturedCondition = rawCondition.Trim();

                Button chipButton = Instantiate(conditionChipTemplate, conditionChipsContainer);
                chipButton.gameObject.SetActive(true);
                chipButton.onClick.RemoveAllListeners();
                chipButton.onClick.AddListener(() => OnConditionSelected?.Invoke(capturedCondition));

                TMP_Text chipText = chipButton.GetComponentInChildren<TMP_Text>();
                if (chipText != null)
                {
                    chipText.enableAutoSizing = true;
                    chipText.fontSizeMin = 18;
                    chipText.fontSizeMax = 26;
                    chipText.text = ResponseParser.FormatDisplayLabel(capturedCondition);
                }

                bool isSelected = string.Equals(
                    capturedCondition,
                    activeCondition,
                    StringComparison.OrdinalIgnoreCase);

                Image chipBg = chipButton.GetComponent<Image>();
                if (chipBg != null)
                {
                    chipBg.color = isSelected ? Mint : Slate;
                    if(chipText) chipText.color=isSelected ? Ink : Color.white;
                    if(isSelected) StartCoroutine(Animate(t=>{ if(chipBg) chipBg.transform.localScale=Vector3.one*Mathf.Lerp(.9f,1,t); }));
                }

                _spawnedChips.Add(chipButton);
            }
        }

        private void ClearConditionChips()
        {
            for (int i = 0; i < _spawnedChips.Count; i++)
            {
                if (_spawnedChips[i] != null)
                {
                    _spawnedChips[i].gameObject.SetActive(false);
                    Destroy(_spawnedChips[i].gameObject);
                }
            }

            _spawnedChips.Clear();
        }

        private void SetConditionChipsInteractable(bool interactable)
        {
            for (int i = 0; i < _spawnedChips.Count; i++)
            {
                if (_spawnedChips[i] != null)
                {
                    _spawnedChips[i].interactable = interactable;
                }
            }
        }

        private void ToggleSettingsPanel()
        {
            if (settingsPanel != null)
            {
                settingsPanel.SetActive(!settingsPanel.activeSelf);
            }
        }

        private void HandleSaveServerUrl()
        {
            if (serverUrlInput == null) return;
            OnServerUrlSaved?.Invoke(serverUrlInput.text);
        }
    }
}
