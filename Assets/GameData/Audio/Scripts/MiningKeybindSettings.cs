using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;

namespace MiningSimulator.Ores
{
    /// <summary>The standalone menu edits a private copy of the gameplay bindings.</summary>
    public sealed class MiningKeybindSettings : MonoBehaviour
    {
        [Serializable] public sealed class BindingRow
        {
            public string labelKey;
            public string actionName;
            public string compositePart;
            public Button button;
            public TextMeshProUGUI label;
            public TextMeshProUGUI value;
            [NonSerialized] public InputAction action;
            [NonSerialized] public int index = -1;
        }
        [SerializeField] private PlayerInput playerInput;
        [SerializeField] private InputActionAsset menuActions;
        private InputActionAsset actions;
        public bool IsRebinding => operation != null;
        [SerializeField] private GameObject controlsPanel;
        [SerializeField] private BindingRow[] rows;
        [SerializeField] private Button openButton, backButton, resetButton;
        [SerializeField] private Button closeButton;
        [SerializeField] private TextMeshProUGUI statusLabel, shortcutLabel;
        [Min(1f), SerializeField] private float rebindTimeoutSeconds = 10f;
        private const string PlayerKey = "MiningSimulator.CustomPlayerBindings.v1";
        private InputActionRebindingExtensions.RebindingOperation operation;
        private BindingRow editing;
        private bool wasEnabled;
        private string previousOverride;
        private MiningAudioSettingsPanel settingsOwner;

        private void Start()
        {
            if (menuActions) actions = Instantiate(menuActions);
            else
            {
                if (!playerInput) playerInput = FindAnyObjectByType<PlayerInput>();
                if (!playerInput) return;
                actions = playerInput.actions;
            }
            if (!actions) return;
            try
            {
                if (PlayerPrefs.HasKey(PlayerKey)) actions.LoadBindingOverridesFromJson(PlayerPrefs.GetString(PlayerKey));
            }
            catch (Exception e) { Debug.LogWarning("Unable to read saved controls: " + e.Message, this); }
            var map = menuActions ? actions.FindActionMap("Player")
                : playerInput.currentActionMap ?? actions.FindActionMap(playerInput.defaultActionMap);
            foreach (var row in rows)
            {
                row.action = map?.FindAction(row.actionName);
                if (row.button != null) row.button.interactable = row.action != null;
                if (row.action != null)
                    for (int i = 0; i < row.action.bindings.Count; i++)
                    {
                        var binding = row.action.bindings[i];
                        if (!binding.isComposite && binding.path.Contains("<Keyboard>") &&
                            (string.IsNullOrEmpty(row.compositePart) || binding.name == row.compositePart))
                        { row.index = i; break; }
                    }
                if (row.button) row.button.onClick.AddListener(() => BeginRebind(row));
            }
            openButton.onClick.AddListener(Open);
            backButton.onClick.AddListener(Close);
            resetButton.onClick.AddListener(ResetBindings);
            closeButton?.onClick.AddListener(Close);
            controlsPanel.SetActive(false);
            RefreshLabels();
        }
        private void OnDestroy()
        {
            if (menuActions && actions) Destroy(actions);
        }

        private void OnEnable()
        {
            MiningLocalization.LanguageChanged += RefreshLabels;
            settingsOwner ??= GetComponent<MiningAudioSettingsPanel>();
            if (settingsOwner != null) settingsOwner.PanelClosed += Close;
        }
        private void OnDisable()
        {
            MiningLocalization.LanguageChanged -= RefreshLabels;
            if (settingsOwner != null) settingsOwner.PanelClosed -= Close;
            Cancel();
        }
        private void Update() { if (operation != null && !controlsPanel.activeInHierarchy) Cancel(); }
        private void Open() { controlsPanel.SetActive(true); controlsPanel.transform.SetAsLastSibling(); RefreshLabels(); controlsPanel.GetComponent<MiningPanelMotion>()?.PlayOpen(); }
        internal bool TryClosePage()
        {
            if (!controlsPanel || !controlsPanel.activeInHierarchy) return false;
            if (!IsRebinding) Close();
            return true;
        }

        private void Close() { Cancel(); if (controlsPanel == null) return; if (controlsPanel.activeInHierarchy && controlsPanel.TryGetComponent(out MiningPanelMotion motion)) motion.PlayClose(); else controlsPanel.SetActive(false); }
        public void BeginRebind(BindingRow row)
        {
            Cancel();
            if (row.action == null || row.index < 0) return;
            editing = row;
            wasEnabled = row.action.enabled;
            previousOverride = row.action.bindings[row.index].overridePath;
            row.action.Disable();
            statusLabel.text = MiningLocalization.Text("PRESS A KEY - ESC TO CANCEL");
            operation = row.action.PerformInteractiveRebinding(row.index)
                .WithExpectedControlType("Button")
                .WithControlsHavingToMatchPath("<Keyboard>/*")
                .WithControlsHavingToMatchPath("<Mouse>/*Button")
                .WithCancelingThrough("<Keyboard>/escape")
                .WithTimeout(rebindTimeoutSeconds)
                .OnCancel(_ => Finish(false))
                .OnComplete(_ => Finish(true));
            operation.Start();
        }
        private void Finish(bool completed)
        {
            var row = editing;
            var op = operation; operation = null; editing = null;
            bool duplicate = completed && row != null && IsReserved(row.action.bindings[row.index].effectivePath);
            if (completed && row != null)
                foreach (var other in rows)
                    if (other != row && other.action != null && other.index >= 0 &&
                        string.Equals(other.action.bindings[other.index].effectivePath,
                            row.action.bindings[row.index].effectivePath, StringComparison.OrdinalIgnoreCase)) duplicate = true;
            if (row != null)
            {
                if (!completed || duplicate)
                {
                    if (previousOverride == null) row.action.RemoveBindingOverride(row.index);
                    else row.action.ApplyBindingOverride(row.index, previousOverride);
                }
                if (wasEnabled) row.action.Enable();
            }
            op?.Dispose();
            if (completed && !duplicate) Save();
            RefreshLabels();
            if (duplicate) statusLabel.text = MiningLocalization.Text("KEY ALREADY IN USE");
        }
        private static bool IsReserved(string path) =>
            path is "<Keyboard>/q" or "<Keyboard>/e" or "<Keyboard>/leftAlt" or "<Keyboard>/escape" or
                "<Keyboard>/leftCtrl" or "<Keyboard>/c";

        private void Cancel() { if (operation != null) operation.Cancel(); }
        public void ResetBindings()
        {
            Cancel();
            foreach (var row in rows) if (row.action != null && row.index >= 0) row.action.RemoveBindingOverride(row.index);
            Save(); RefreshLabels();
        }
        private void Save()
        {
            PlayerPrefs.SetString(PlayerKey, actions.SaveBindingOverridesAsJson());
            PlayerPrefs.Save();
        }
        private void RefreshLabels()
        {
            if (rows == null) return;
            foreach (var row in rows)
            {
                if (row.label != null) row.label.text = MiningLocalization.Text(row.labelKey);
                if (row.value != null) row.value.text = row.action != null && row.index >= 0 ? row.action.GetBindingDisplayString(row.index) : "—";
            }
            if (shortcutLabel) shortcutLabel.text = MiningLocalization.TextKey("SETTINGS_SURVIVOR_SHORTCUTS",
                "Q Ability | E Interact | Alt Cursor | Wheel Zoom");
            if (statusLabel != null && operation == null) statusLabel.text = MiningLocalization.Text("CLICK TO CHANGE KEY");
            SetText(openButton, "CONTROLS"); SetText(backButton, "BACK"); SetText(resetButton, "RESET KEYS");
        }
        private static void SetText(Button button, string key)
        {
            var text = button != null ? button.GetComponentInChildren<TextMeshProUGUI>(true) : null;
            if (text != null) text.text = MiningLocalization.Text(key);
        }
    }
}
