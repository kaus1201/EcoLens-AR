using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using EcoLens.Api;

namespace EcoLens.UI
{
    public partial class UIManager
    {
        public event Action OnPickItem;

        private Button _pickButton;
        private GameObject _picker;
        private TMP_InputField _itemSearch;
        private RectTransform _itemList;
        private ScrollRect _itemScroll;
        private List<WasteResult> _catalog;
        private IReadOnlyList<WasteResult> _pickerDetections;
        private Action<WasteResult, bool> _chooseItem;

        private void PrepareItemButton()
        {
            if (scanButton == null || clearButton == null) return;
            var parent = scanButton.transform.parent;
            _pickButton = ClonePickerButton(parent, "Browse items", () => OnPickItem?.Invoke());
            Place((RectTransform)scanButton.transform, new Vector2(.02f, 0), new Vector2(.44f, 1));
            Place((RectTransform)_pickButton.transform, new Vector2(.46f, .08f), new Vector2(.77f, .92f));
            Place((RectTransform)clearButton.transform, new Vector2(.79f, .08f), new Vector2(.98f, .92f));
        }

        private void SetPickerButton(bool resultShown)
        {
            _pickButton.GetComponentInChildren<TMP_Text>(true).text =
                resultShown ? "Wrong item?" : "Browse items";
        }

        public void ShowDetectedCount(int count)
        {
            if (_pickButton != null)
                _pickButton.GetComponentInChildren<TMP_Text>(true).text = $"Choose item ({count})";
        }

        public void ShowItemPicker(IReadOnlyList<WasteResult> detections, Action<WasteResult, bool> choose, byte[] jpeg)
        {
            if (_picker == null) CreateItemPicker();
            _pickerDetections = detections;
            _chooseItem = choose;
            _picker.transform.SetAsLastSibling();
            _picker.SetActive(true);
            _itemSearch.SetTextWithoutNotify(string.Empty);
            ShowScanPreview(jpeg);
            FilterItems(string.Empty);
        }

        private Texture2D _photo;
        private RectTransform _preview;
        private Button _previewToggle;

        private void ClosePicker()
        {
            _itemSearch.DeactivateInputField();
            _picker.SetActive(false);
            ReleasePreview();
        }

        private void OnDestroy() => ReleasePreview();

        private void ReleasePreview()
        {
            if (_preview != null)
            {
                _preview.gameObject.SetActive(false);
                Destroy(_preview.gameObject);
                _preview = null;
            }
            if (_photo != null) Destroy(_photo);
            _photo = null;
        }

        private void SetPreviewVisible(bool show)
        {
            show = show && _preview != null;
            if (_preview != null) _preview.gameObject.SetActive(show);
            if (_previewToggle != null)
            {
                _previewToggle.gameObject.SetActive(_preview != null);
                _previewToggle.GetComponentInChildren<TMP_Text>(true).text =
                    show ? "Tap a box  /  Show list" : "Show scanned photo";
            }
            _itemScroll.gameObject.SetActive(!show);
            _itemSearch.gameObject.SetActive(!show);
        }

        private void ShowScanPreview(byte[] jpeg)
        {
            ReleasePreview();
            if (jpeg == null || _pickerDetections.Count == 0)
            {
                SetPreviewVisible(false);
                return;
            }
            _photo = new Texture2D(2, 2, TextureFormat.RGB24, false);
            if (!_photo.LoadImage(jpeg, true))
            {
                ReleasePreview();
                SetPreviewVisible(false);
                return;
            }

            var panel = (RectTransform)_picker.transform;
            Canvas.ForceUpdateCanvases();
            var image = new GameObject("Scanned frame", typeof(RectTransform), typeof(RawImage));
            _preview = (RectTransform)image.transform;
            _preview.SetParent(panel, false);
            _preview.anchorMin = _preview.anchorMax = new Vector2(.5f, .46f);
            _preview.anchoredPosition = Vector2.zero;
            float scale = Mathf.Min(.94f * panel.rect.width / _photo.width,
                                    .84f * panel.rect.height / _photo.height);
            _preview.sizeDelta = new Vector2(_photo.width, _photo.height) * scale;
            image.GetComponent<RawImage>().texture = _photo;

            for (int index = 0; index < _pickerDetections.Count; index++)
            {
                var item = _pickerDetections[index];
                var box = item?.Object?.BboxNormalized;
                if (box == null || box.Count != 4 || box[2] <= box[0] || box[3] <= box[1]) continue;
                AddDetectionBox(item, index, new Vector2(box[0], 1f - box[3]),
                    new Vector2(box[2], 1f - box[1]));
            }
            if (_preview.childCount == 0) ReleasePreview();
            SetPreviewVisible(true);
        }

        private void AddDetectionBox(WasteResult item, int index, Vector2 min, Vector2 max)
        {
            var target = new GameObject("Detection " + index, typeof(RectTransform), typeof(Image), typeof(Button));
            var rect = (RectTransform)target.transform;
            rect.SetParent(_preview, false);
            Place(rect, min, max);
            var tint = target.GetComponent<Image>();
            tint.color = new Color(.10f, .95f, .66f, .10f);
            var button = target.GetComponent<Button>();
            button.targetGraphic = tint;
            button.onClick.AddListener(() =>
            {
                ClosePicker();
                _chooseItem(item, true);
            });

            // Smaller overlapping objects receive taps before larger regions.
            float area = rect.rect.width * rect.rect.height;
            for (int i = 0; i < _preview.childCount - 1; i++)
            {
                var sibling = ((RectTransform)_preview.GetChild(i)).rect;
                if (sibling.width * sibling.height < area)
                {
                    rect.SetSiblingIndex(i);
                    break;
                }
            }
            Edge(rect, Vector2.zero, Vector2.right, new Vector2(0, 4));
            Edge(rect, Vector2.up, Vector2.one, new Vector2(0, 4));
            Edge(rect, Vector2.zero, Vector2.up, new Vector2(4, 0));
            Edge(rect, Vector2.right, Vector2.one, new Vector2(4, 0));

            var tag = new GameObject("Label", typeof(RectTransform), typeof(Image));
            tag.transform.SetParent(rect, false);
            var background = tag.GetComponent<Image>();
            background.color = new Color(.02f, .16f, .14f, .97f);
            background.raycastTarget = false;
            var tagRect = (RectTransform)tag.transform;
            tagRect.anchorMin = tagRect.anchorMax = tagRect.pivot = Vector2.up;
            tagRect.anchoredPosition = Vector2.zero;
            tagRect.sizeDelta = new Vector2(Mathf.Min(rect.rect.width, 300), Mathf.Min(rect.rect.height, 52));
            var text = Instantiate(scanButtonLabel, tagRect);
            Place(text.rectTransform, Vector2.zero, Vector2.one);
            text.raycastTarget = false;
            text.enableAutoSizing = true;
            text.fontSizeMin = 13;
            text.fontSizeMax = 26;
            text.text = rect.rect.width < 95 ? $"{index + 1}" : $"{index + 1}  {Label(item)}";
        }

        private static void Edge(RectTransform parent, Vector2 min, Vector2 max, Vector2 thickness)
        {
            var edge = new GameObject("Outline", typeof(RectTransform), typeof(Image));
            var rect = (RectTransform)edge.transform;
            rect.SetParent(parent, false);
            Place(rect, min, max);
            rect.sizeDelta = thickness;
            var image = edge.GetComponent<Image>();
            image.raycastTarget = false;
            image.color = new Color(.15f, 1f, .72f);
        }

        private void CreateItemPicker()
        {
            var parent = scanButton.transform.parent.parent;
            var panel = new GameObject("ItemPicker", typeof(RectTransform), typeof(Image));
            _picker = panel;
            panel.transform.SetParent(parent, false);
            Place((RectTransform)panel.transform, Vector2.zero, Vector2.one);
            panel.GetComponent<Image>().color = new Color(.06f, .10f, .13f, 1f);

            var close = ClonePickerButton(panel.transform, "Close", ClosePicker);
            Place((RectTransform)close.transform, new Vector2(.69f, .92f), new Vector2(.97f, .99f));

            _previewToggle = ClonePickerButton(panel.transform, "Show list", () =>
                SetPreviewVisible(_preview != null && !_preview.gameObject.activeSelf));
            Place((RectTransform)_previewToggle.transform, new Vector2(.03f, .92f), new Vector2(.66f, .99f));

            _itemSearch = Instantiate(serverUrlInput, panel.transform);
            _itemSearch.gameObject.SetActive(true);
            _itemSearch.onValueChanged = new TMP_InputField.OnChangeEvent();
            _itemSearch.onEndEdit = new TMP_InputField.SubmitEvent();
            _itemSearch.onSubmit = new TMP_InputField.SubmitEvent();
            _itemSearch.contentType = TMP_InputField.ContentType.Standard;
            _itemSearch.characterLimit = 60;
            if (_itemSearch.placeholder is TMP_Text hint) hint.text = "Search all 72 items";
            Place((RectTransform)_itemSearch.transform, new Vector2(.03f, .85f), new Vector2(.97f, .915f));
            _itemSearch.onValueChanged.AddListener(FilterItems);
            _itemSearch.onSelect.AddListener(_ => SetPreviewVisible(false));

            var viewport = new GameObject("ItemListViewport", typeof(RectTransform), typeof(Image),
                typeof(RectMask2D), typeof(ScrollRect));
            viewport.transform.SetParent(panel.transform, false);
            viewport.GetComponent<Image>().color = Color.clear;
            var view = (RectTransform)viewport.transform;
            Place(view, new Vector2(.03f, .02f), new Vector2(.97f, .84f));

            var content = new GameObject("ItemList", typeof(RectTransform), typeof(VerticalLayoutGroup),
                typeof(ContentSizeFitter));
            _itemList = (RectTransform)content.transform;
            _itemList.SetParent(view, false);
            Place(_itemList, new Vector2(0, 1), Vector2.one);
            _itemList.pivot = new Vector2(.5f, 1);
            var layout = content.GetComponent<VerticalLayoutGroup>();
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandHeight = false;
            layout.spacing = 9;
            content.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            _itemScroll = viewport.GetComponent<ScrollRect>();
            _itemScroll.viewport = view;
            _itemScroll.content = _itemList;
            _itemScroll.horizontal = false;
            _itemScroll.movementType = ScrollRect.MovementType.Clamped;

            var data = Resources.Load<TextAsset>("WasteCatalog");
            if (data != null && ResponseParser.TryParseAnalyzeResponse(data.text, out var response, out _))
                _catalog = response.Results;
        }

        private void FilterItems(string query)
        {
            foreach (Transform row in _itemList)
            {
                row.gameObject.SetActive(false);
                Destroy(row.gameObject);
            }

            string search = query.Trim().Replace('_', ' ');
            var detections = _pickerDetections;
            for (int i = 0; i < detections.Count; i++)
            {
                var item = detections[i];
                if (item?.Object == null || !Matches(item, search)) continue;
                var center = ResponseParser.BboxNormalizedToUnityViewportCenter(item.Object.BboxNormalized);
                string horizontal = center.x < .38f ? "left" : center.x > .62f ? "right" : "center";
                string vertical = center.y < .38f ? "bottom" : center.y > .62f ? "top" : "middle";
                AddItemRow($"Detected {i + 1} · {Label(item)} · {vertical} {horizontal}", item, true);
            }

            bool anyManualMatches = false;
            if (_catalog != null)
            {
                foreach (var item in _catalog)
                {
                    if (!Matches(item, search)) continue;
                    anyManualMatches = true;
                    AddItemRow($"Manual · {Label(item)}", item, false);
                }
            }

            if (!anyManualMatches)
            {
                var message = ClonePickerButton(_itemList,
                    _catalog == null ? "Item catalog unavailable" : "No catalog matches", () => {});
                message.interactable = false;
                SizeRow(message);
            }

            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate(_itemList);
            _itemScroll.StopMovement();
            _itemScroll.verticalNormalizedPosition = 1;
        }

        private static string Label(WasteResult item) => ResponseParser.FormatDisplayLabel(item.Object?.Label);

        private static bool Matches(WasteResult item, string query) =>
            Label(item).IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;

        private void AddItemRow(string title, WasteResult item, bool detected)
        {
            var row = ClonePickerButton(_itemList, title, () =>
            {
                ClosePicker();
                _chooseItem(item, detected);
            });
            SizeRow(row);
        }

        private static void SizeRow(Button row)
        {
            var size = row.GetComponent<LayoutElement>() ?? row.gameObject.AddComponent<LayoutElement>();
            size.preferredHeight = 86;
        }

        private Button ClonePickerButton(Transform parent, string title, Action click)
        {
            var button = Instantiate(scanButton, parent);
            button.gameObject.SetActive(true);
            button.interactable = true;
            button.onClick = new Button.ButtonClickedEvent();
            button.onClick.AddListener(() => click());
            var label = button.GetComponentInChildren<TMP_Text>(true);
            label.enableAutoSizing = true;
            label.fontSizeMin = 18;
            label.fontSizeMax = 30;
            label.text = title;
            Paint(button,Slate,Color.white);
            return button;
        }

        private static void Place(RectTransform rect, Vector2 min, Vector2 max)
        {
            rect.anchorMin = min;
            rect.anchorMax = max;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }
    }
}
