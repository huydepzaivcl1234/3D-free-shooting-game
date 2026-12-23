using System;
using System.Text;
using TMPro;
using Unity.Collections;
using UnityEngine;

namespace MiningSimulator.Ores
{
    internal sealed partial class CoopRoom
    {
        const string NameKey = "Multiplayer.CharacterName";
        internal const int NameLimit = 16;
        static readonly UTF8Encoding WireEncoding = new(false, true);
        internal static string SavedName => GameSave.GetString(NameKey);
        internal string LocalName { get; private set; }
        internal string PartnerName { get; private set; }
        internal TMP_FontAsset NameFont;
        Transform nameTag;
        Camera tagView;

        internal static string CleanName(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return null;
            string name;
            try { name = value.Trim().Normalize(NormalizationForm.FormC); }
            catch (ArgumentException) { return null; }
            if (name.Length > NameLimit) return null;
            bool hasLetterOrDigit = false;
            foreach (char c in name)
            {
                if (char.IsLetterOrDigit(c)) hasLetterOrDigit = true;
                else if (c != ' ' && c != '-' && c != '_') return null;
            }
            return hasLetterOrDigit ? name : null;
        }

        internal static bool SaveName(string name)
        {
            if (GameSave.InRoom || GameSave.SuppressWrites || !GameSave.Store.Writable) return false;
            if (name != SavedName) GameSave.SetString(NameKey, name);
            return GameSave.Flush() && SavedName == name;
        }

        // The name is the final field of each reliable greeting. Do not replicate
        // profile keys or send strings in the per-frame movement packets.
        void WriteName(ref DataStreamWriter writer)
        {
            foreach (byte b in WireEncoding.GetBytes(LocalName)) writer.WriteByte(b);
        }

        bool ReadName(ref DataStreamReader reader, int headerSize)
        {
            int size = reader.Length - headerSize;
            if (size < 1 || size > NameLimit * 3) return false;
            var bytes = new byte[size];
            for (int i = 0; i < size; i++) bytes[i] = reader.ReadByte();
            try { PartnerName = CleanName(WireEncoding.GetString(bytes)); }
            catch (DecoderFallbackException) { return false; }
            return PartnerName != null;
        }

        void CreateNameTag()
        {
            var text = new GameObject("Partner name", typeof(RectTransform)).AddComponent<TextMeshPro>();
            nameTag = text.transform;
            nameTag.SetParent(avatar.transform, false);
            if (NameFont) text.font = NameFont;
            text.rectTransform.sizeDelta = new Vector2(4f, .55f);
            text.alignment = TextAlignmentOptions.Center;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.richText = false;
            text.raycastTarget = false;
            text.fontSize = 3.4f;
            text.color = new Color32(147,255,224,255);
            text.text = PartnerName;
            text.renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        void LateUpdate()
        {
            if (!nameTag || !avatar || !avatar.activeSelf) return;
            if (!tagView || !tagView.isActiveAndEnabled) tagView = Camera.main;
            if (!tagView) return;
            nameTag.SetPositionAndRotation(avatar.transform.position + Vector3.up * 2.35f, tagView.transform.rotation);
        }
    }
}