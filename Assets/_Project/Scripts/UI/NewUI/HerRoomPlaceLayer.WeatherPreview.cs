using System;
using AICompanion.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AICompanion.NewUI
{
    sealed partial class HerRoomPlaceLayer
    {
        const string YardWeatherFlag = "--yard-weather-preview";

        RectTransform _yardPreview;
        TextMeshProUGUI _yardPreviewLabel;
        float _previewHour = -1f;
        public float PreviewYardGust { get; private set; }

        public float PreviewYardHour(float actual) => _previewHour >= 0f ? _previewHour : actual;

        void BuildYardWeatherPreview()
        {
            if (Array.IndexOf(Environment.GetCommandLineArgs(), YardWeatherFlag) < 0 || !QaGuard.Require(YardWeatherFlag))
                return;

            var panel = HappiUiKit.Panel(_shell.transform, "Yard weather preview", new Color(0.08f, 0.11f, 0.16f, 0.95f), true);
            _yardPreview = panel.rectTransform;
            _yardPreview.anchorMin = new Vector2(0f, 0f);
            _yardPreview.anchorMax = new Vector2(0f, 0f);
            _yardPreview.pivot = new Vector2(0f, 0f);
            _yardPreview.anchoredPosition = new Vector2(8f, 8f);
            _yardPreview.sizeDelta = new Vector2(212f, 66f);

            _yardPreviewLabel = HappiUiKit.Text(_yardPreview, "Time", "Yard time · live", 13f, Color.white,
                TextAlignmentOptions.Left, false);
            HappiUiKit.Place(_yardPreviewLabel.rectTransform, 8f, 5f, 196f, 17f);
            var track = HappiUiKit.Panel(_yardPreview, "Time slider", new Color(0.32f, 0.42f, 0.54f), true);
            HappiUiKit.Place(track.rectTransform, 9f, 25f, 194f, 13f);
            var handleArea = HappiUiKit.Rect(track.transform, "Handle travel");
            HappiUiKit.Stretch(handleArea, 5f, 0f, 5f, 0f);
            var handle = HappiUiKit.Panel(handleArea, "Hour handle", Color.white, true);
            handle.rectTransform.sizeDelta = new Vector2(9f, 13f);

            var slider = track.gameObject.AddComponent<Slider>();
            slider.handleRect = handle.rectTransform;
            slider.targetGraphic = handle;
            slider.maxValue = 1439f;
            slider.wholeNumbers = true;
            slider.value = 720f;
            var navigation = slider.navigation;
            navigation.mode = Navigation.Mode.None;
            slider.navigation = navigation;
            slider.onValueChanged.AddListener(SetYardPreviewMinute);

            var live = HappiUiKit.Button(_yardPreview, "Live time", "Live time", 12f, () =>
            {
                _previewHour = -1f;
                _yardPreviewLabel.text = "Yard time · live";
            });
            HappiUiKit.Place(live.Rect, 9f, 44f, 92f, 17f);
            var gust = HappiUiKit.Button(_yardPreview, "Gust", "Gust off", 12f, null);
            gust.Button.onClick.AddListener(() =>
            {
                PreviewYardGust = PreviewYardGust > 0f ? 0f : 0.75f;
                gust.Label.text = PreviewYardGust > 0f ? "Gust on" : "Gust off";
            });
            HappiUiKit.Place(gust.Rect, 111f, 44f, 92f, 17f);
            _yardPreview.gameObject.SetActive(false);
        }

        void SetYardPreviewMinute(float value)
        {
            var minute = Mathf.RoundToInt(value);
            _previewHour = minute / 60f;
            _yardPreviewLabel.text = $"Yard time · {minute / 60:00}:{minute % 60:00}";
        }

        void ShowYardWeatherPreview()
        {
            if (_yardPreview == null)
                return;
            _yardPreview.gameObject.SetActive(_yardActive);
            _yardPreview.SetAsLastSibling();
        }
    }
}