using System;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MiningSimulator.Ores
{
    internal sealed class FloatingDamageLabel : TextMeshProUGUI
    {
        internal Mesh PopupMesh { get; private set; }

        internal void Initialize(Material outline)
        {
            maskable = false;
            raycastTarget = false;
            richText = false;
            isTextObjectScaleStatic = true;
            PopupMesh = new Mesh { name = "Pooled damage number" };
            PopupMesh.MarkDynamic();
            canvasRenderer.materialCount = 1;
            fontSharedMaterial = outline;
            canvasRenderer.SetMaterial(outline, 0);
            canvasRenderer.SetTexture(outline.mainTexture);
        }

        protected override void SetSharedMaterial(Material material)
        {
            if (!PopupMesh) { base.SetSharedMaterial(material); return; }
            // Both presets use the same atlas, shader, padding and vertex format.
            m_sharedMaterial = material;
            canvasRenderer.SetMaterial(material, 0);
        }

        public override void Rebuild(CanvasUpdate update)
        {
            if (!PopupMesh) base.Rebuild(update);
        }

        public override void SetVerticesDirty()
        {
            if (!PopupMesh) base.SetVerticesDirty();
        }

        public override void SetLayoutDirty()
        {
            if (!PopupMesh) base.SetLayoutDirty();
        }

        public override void SetMaterialDirty()
        {
            if (!PopupMesh) base.SetMaterialDirty();
        }

        protected override void OnDestroy()
        {
            if (PopupMesh) Destroy(PopupMesh);
            base.OnDestroy();
        }
    }

    internal sealed class FloatingDamageGlyphs
    {
        // A finite float needs at most 39 integral digits, plus three marks.
        private const int MaxGlyphs = 48;
        private readonly TextMeshProUGUI template;
        private readonly Glyph[] numerals = new Glyph[12];
        private readonly char[] digits = new char[MaxGlyphs];
        private readonly Vector3[] positions = new Vector3[MaxGlyphs * 4];
        private readonly Vector4[] atlas = new Vector4[MaxGlyphs * 4];
        private readonly Vector2[] sdf = new Vector2[MaxGlyphs * 4];
        private readonly Color32[] colors = new Color32[MaxGlyphs * 4];
        private readonly int[] indices = new int[MaxGlyphs * 6];
        private Glyph[] dodge = Array.Empty<Glyph>();

        private struct Glyph
        {
            public TMP_Vertex bl, tl, tr, br;
            public float origin, advance;
        }

        internal FloatingDamageGlyphs(TextMeshProUGUI template)
        {
            this.template = template;
            const string symbols = "0123456789!.";
            for (int i = 0; i < symbols.Length; i++)
            {
                template.SetText(symbols[i].ToString());
                template.ForceMeshUpdate();
                numerals[i] = Read(template.textInfo.characterInfo[0]);
            }
            for (int i = 0; i < MaxGlyphs; i++)
            {
                int vertex = i * 4;
                int index = i * 6;
                indices[index] = vertex;
                indices[index + 1] = vertex + 1;
                indices[index + 2] = vertex + 2;
                indices[index + 3] = vertex + 2;
                indices[index + 4] = vertex + 3;
                indices[index + 5] = vertex;
            }
        }

        internal void BakeDodge(string text)
        {
            template.SetText(text);
            template.ForceMeshUpdate();
            var info = template.textInfo;
            var glyphs = new Glyph[Mathf.Min(MaxGlyphs, info.characterCount)];
            int count = 0;
            for (int i = 0; i < glyphs.Length; i++)
            {
                var character = info.characterInfo[i];
                if (character.isVisible) glyphs[count++] = Read(character);
            }
            Array.Resize(ref glyphs, count);
            dodge = glyphs;
        }

        private static Glyph Read(TMP_CharacterInfo c) => new()
        {
            bl = c.vertex_BL, tl = c.vertex_TL, tr = c.vertex_TR, br = c.vertex_BR,
            origin = c.origin, advance = c.xAdvance - c.origin
        };

        internal void Draw(FloatingDamageLabel label, float amount, int style, Color32 color)
        {
            int count;
            if (style == 4)
            {
                count = dodge.Length;
                for (int i = 0; i < count; i++) Write(dodge[i], i, 0f, color);
            }
            else
            {
                amount.TryFormat(digits, out int length, amount < .01f ? "0.####" : amount < 1f ? "0.##" : "F0",
                    CultureInfo.InvariantCulture);
                count = length + style;
                float width = numerals[10].advance * style;
                for (int i = 0; i < length; i++) width += numerals[digits[i] == '.' ? 11 : digits[i] - '0'].advance;
                float x = -.5f * width;
                for (int i = 0; i < count; i++)
                {
                    var glyph = numerals[i >= length ? 10 : digits[i] == '.' ? 11 : digits[i] - '0'];
                    Write(glyph, i, x - glyph.origin, color);
                    x += glyph.advance;
                }
            }

            int vertices = count * 4;
            var mesh = label.PopupMesh;
            mesh.Clear(false);
            mesh.SetVertices(positions, 0, vertices);
            mesh.SetUVs(0, atlas, 0, vertices);
            mesh.SetUVs(1, sdf, 0, vertices);
            mesh.SetColors(colors, 0, vertices);
            mesh.SetIndices(indices, 0, count * 6, MeshTopology.Triangles, 0, false);
            mesh.RecalculateBounds();
            label.canvasRenderer.SetMesh(mesh);
        }

        private void Write(Glyph glyph, int index, float offset, Color32 color)
        {
            int i = index * 4;
            WriteVertex(glyph.bl, i, offset, color);
            WriteVertex(glyph.tl, i + 1, offset, color);
            WriteVertex(glyph.tr, i + 2, offset, color);
            WriteVertex(glyph.br, i + 3, offset, color);
        }

        private void WriteVertex(TMP_Vertex vertex, int index, float offset, Color32 color)
        {
            positions[index] = vertex.position;
            positions[index].x += offset;
            atlas[index] = vertex.uv;
            sdf[index] = vertex.uv2;
            colors[index] = color;
        }
    }
}
