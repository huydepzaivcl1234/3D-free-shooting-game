using System.Collections.Generic;
using MiningSimulator.Ores;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace GameData.Player.Script
{
    internal sealed class ChaosStatPopup : MonoBehaviour
    {
        private const int Capacity = 8, PendingCapacity = 32;
        private const float Lifetime = 1.6f, Stagger = .25f;
        private static readonly Vector2 StartPosition = new(72f, 54f);
        private readonly TextMeshProUGUI[] labels = new TextMeshProUGUI[Capacity];
        private readonly Entry[] entries = new Entry[Capacity];
        private readonly string[] formats = new string[ChaosBlessing.Pool.Length];
        private readonly Queue<Entry> pending = new(PendingCapacity);
        private PlayerStats player;
        private int head, count;
        private float clock, nextStart;

        private struct Entry
        {
            internal ChaosBlessing.Roll roll;
            internal Color tint;
            internal float begin;
        }

        internal void Initialize(PlayerStats owner, TMP_FontAsset font)
        {
            player = owner;
            var root = new GameObject("Chaos Bless Notifications", typeof(Canvas), typeof(CanvasScaler));
            root.transform.SetParent(transform, false);
            var canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 2000;
            var scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = .5f;
            for (int i = 0; i < labels.Length; i++)
            {
                var label = new GameObject("Stat notification", typeof(RectTransform), typeof(TextMeshProUGUI))
                    .GetComponent<TextMeshProUGUI>();
                label.transform.SetParent(root.transform, false);
                if (font) label.font = font;
                label.alignment = TextAlignmentOptions.Left;
                label.fontSize = 27f;
                label.fontStyle = FontStyles.Bold;
                label.textWrappingMode = TextWrappingModes.NoWrap;
                label.richText = false;
                label.raycastTarget = false;
                label.rectTransform.anchorMin = label.rectTransform.anchorMax = Vector2.one * .5f;
                label.rectTransform.sizeDelta = new Vector2(510f, 38f);
                label.rectTransform.pivot = new Vector2(0f, .5f);
                labels[i] = label;
            }
            RefreshFormats();
            MiningLocalization.LanguageChanged += RefreshFormats;
            player.ChaosStatRolled += OnStatRolled;
        }

        private void RefreshFormats()
        {
            for (int i = 0; i < formats.Length; i++)
            {
                var stat = ChaosBlessing.Pool[i];
                formats[i] = MiningLocalization.TextKey(stat.Key, stat.Fallback);
            }

            foreach (var label in labels)
            {
                foreach (var format in formats)
                {
                    label.SetText(format, 123456789f);
                    label.ForceMeshUpdate();
                }
                label.SetText(string.Empty);
                label.canvasRenderer.SetAlpha(0f);
            }

            for (int i = 0; i < count; i++)
            {
                int slot = (head + i) % Capacity;
                if (entries[slot].begin >= 0f) Write(slot);
            }
        }

        private void OnStatRolled(ChaosBlessing.Roll roll, int rarity)
        {
            if (pending.Count == PendingCapacity) pending.Dequeue();
            pending.Enqueue(new Entry { roll = roll, tint = DraftRarity.Color(rarity), begin = -1f });
        }

        private void LateUpdate()
        {
            if (count == 0 && pending.Count == 0) return;
            clock += Time.unscaledDeltaTime;
            while (count > 0 && entries[head].begin >= 0f && clock - entries[head].begin >= Lifetime)
                RemoveOldest();
            while (count < Capacity && pending.TryDequeue(out var next))
                entries[(head + count++) % Capacity] = next;

            for (int i = 0; i < count; i++)
            {
                int slot = (head + i) % Capacity;
                ref var entry = ref entries[slot];
                if (entry.begin < 0f)
                {
                    if (clock < nextStart) break;
                    entry.begin = clock;
                    nextStart = clock + Stagger;
                    Write(slot);
                }

                float age = clock - entry.begin;
                var label = labels[slot];
                label.rectTransform.anchoredPosition = StartPosition + Vector2.up * (age * 156f);
                label.canvasRenderer.SetAlpha(Mathf.Clamp01((Lifetime - age) / .55f));
            }
        }

        private void Write(int slot)
        {
            var entry = entries[slot];
            labels[slot].SetText(formats[entry.roll.Index], entry.roll.Amount);
            labels[slot].canvasRenderer.SetColor(entry.tint);
        }

        private void RemoveOldest()
        {
            labels[head].canvasRenderer.SetAlpha(0f);
            head = (head + 1) % Capacity;
            count--;
        }

        private void OnDestroy()
        {
            MiningLocalization.LanguageChanged -= RefreshFormats;
            if (player) player.ChaosStatRolled -= OnStatRolled;
        }
    }
}
