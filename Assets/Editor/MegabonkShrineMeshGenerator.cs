using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

public static class MegabonkShrineMeshGenerator
{
    private const string Output = "Assets/GameData/Survivor/Shrines";
    private const int AtlasSize = 128;
    private const int TileSize = 32;
    private const float ChargeRadius = 3.5f;
    private static readonly string[] ShrineNames =
        { "ChargeShrine", "GreedShrine", "ChallengeShrine", "BloodyShrine" };

    // Matches the UV tile assignments in ArtSource/Shrines/build_shrines.py.
    private static readonly Color32[] Palette =
    {
        new(113, 117, 115, 255), new(84, 94, 68, 255), new(64, 42, 28, 255), new(138, 96, 54, 255),
        new(194, 173, 127, 255), new(51, 39, 29, 255), new(89, 246, 255, 255), new(255, 40, 25, 255),
        new(159, 177, 190, 255), new(150, 91, 250, 255), new(95, 23, 26, 255), new(28, 30, 34, 255),
        new(166, 159, 139, 255), new(70, 76, 77, 255), new(144, 139, 162, 255), new(91, 67, 44, 255)
    };

    [MenuItem("Tools/Survivor/Build PS1 Shrine Prefabs")]
    public static void Generate()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Exit Play Mode before rebuilding shrine assets.");
        var lit = Shader.Find("Universal Render Pipeline/Simple Lit");
        var vfxShader = Shader.Find("Survivor/Shrines/Emissive VFX");
        if (!lit || !vfxShader) throw new InvalidOperationException("The shrine URP shaders are unavailable.");

        // Resolve every source before generating assets.
        var filters = new MeshFilter[ShrineNames.Length];
        for (int i = 0; i < ShrineNames.Length; i++)
        {
            var source = AssetDatabase.LoadAssetAtPath<GameObject>($"{Output}/Source/{ShrineNames[i]}.fbx");
            filters[i] = source ? source.GetComponentInChildren<MeshFilter>(true) : null;
            if (!filters[i] || !filters[i].sharedMesh || filters[i].sharedMesh.subMeshCount != 1)
                throw new InvalidOperationException($"Expected one mesh with one submesh in {ShrineNames[i]}.fbx.");
        }

        var ringMesh = SaveAsset(BuildEffectMesh(false), "ChargeShrine_ChargeRing_Mesh");
        var auraMesh = SaveAsset(BuildEffectMesh(true), "ChallengeShrine_FlameAura_Mesh");
        var ringMaterial = BuildEffect(vfxShader, "ChargeShrine_RuneRing", new Color(.03f, 1.35f, 2.45f, .9f), false);
        var auraMaterial = BuildEffect(vfxShader, "ChallengeShrine_FlameAura", new Color(.78f, .13f, 1.55f, .67f), true);
        for (int i = 0; i < ShrineNames.Length; i++)
        {
            string name = ShrineNames[i];
            var source = filters[i];
            var mesh = new Mesh();
            mesh.CombineMeshes(new[]
            {
                new CombineInstance { mesh = source.sharedMesh, transform = source.transform.localToWorldMatrix }
            });
            var storedMesh = SaveAsset(mesh, name + "_Mesh");
            var color = SaveAsset(BuildAtlas(i, false), name + "_Albedo");
            var glow = SaveAsset(BuildAtlas(i, true), name + "_Emission");
            var material = new Material(lit) { enableInstancing = true };
            material.SetTexture("_BaseMap", color);
            material.SetTexture("_EmissionMap", glow);
            material.SetFloat("_Smoothness", .09f);
            material.SetFloat("_SpecularHighlights", 1f);
            material.SetColor("_EmissionColor", Color.white * (i == 2 ? 2.4f : 3.1f));
            if (i != 3) material.EnableKeyword("_EMISSION");
            var storedMaterial = SaveMaterial(material, name);

            var root = new GameObject(name);
            try
            {
                AddRenderer(root, storedMesh, storedMaterial);
                if (i is 0 or 2)
                {
                    var effect = new GameObject(i == 0 ? "Charge Ring (3.5 m radius)" : "Purple Flame Aura");
                    effect.transform.SetParent(root.transform, false);
                    var view = AddRenderer(effect, i == 0 ? ringMesh : auraMesh, i == 0 ? ringMaterial : auraMaterial);
                    view.shadowCastingMode = ShadowCastingMode.Off;
                    view.receiveShadows = false;
                }
                if (!PrefabUtility.SaveAsPrefabAsset(root, $"{Output}/{name}.prefab"))
                    throw new InvalidOperationException($"Could not save {name}.prefab.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        BuildSuccShrine();
        AssetDatabase.SaveAssets();
        Debug.Log($"Saved shrine prefabs in {Output}.");
    }

    private static void BuildSuccShrine()
    {
        var positions = new System.Collections.Generic.List<Vector3>(420);
        var indices = new System.Collections.Generic.List<int>(480);
        var uv = new System.Collections.Generic.List<Vector2>(420);
        Stone(0,.20f,.50f,.41f,13);
        Stone(.16f,.53f,.41f,.32f,1);
        Stone(.48f,1.0f,.34f,.30f,0);
        Stone(.94f,1.51f,.34f,.29f,0);

        Vector3 previous = RunePoint(0);
        for (int i=1; i<=30; i++)
        {
            Vector3 next = RunePoint(i);
            Vector3 sideways = Vector3.Cross(Vector3.forward,next-previous).normalized*.016f;
            Face(previous+sideways, next+sideways, next-sideways, previous-sideways, 6);
            previous = next;
        }
        var mesh = new Mesh();
        mesh.SetVertices(positions);
        mesh.SetUVs(0,uv);
        mesh.SetTriangles(indices,0);
        mesh.RecalculateNormals();
        var root = new GameObject("SuccShrine");
        try
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>($"{Output}/ChargeShrine.mat");
            AddRenderer(root,SaveAsset(mesh,"SuccShrine_Mesh"),mat);
            if (!PrefabUtility.SaveAsPrefabAsset(root,$"{Output}/SuccShrine.prefab"))
                throw new InvalidOperationException("Could not save SuccShrine.prefab.");
        }
        finally { UnityEngine.Object.DestroyImmediate(root); }

        Vector3 RunePoint(int i)
        {
            float angle = i*.42f;
            float r = .011f+i*.006f;
            return new Vector3(Mathf.Cos(angle)*r,1.20f+Mathf.Sin(angle)*r,.275f);
        }

        void Stone(float bottom,float top,float halfWidth,float depth,int tile)
        {
            Vector3 Ring(int corner,int row)
            {
                float angle = Mathf.PI*.25f*corner+Mathf.PI/8f;
                float inset = row is 0 or 3 ? .81f : 1f;
                float y = row switch { 0=>bottom, 1=>bottom+.058f, 2=>top-.069f, _=>top };
                return new Vector3(Mathf.Cos(angle)*halfWidth*inset,y,Mathf.Sin(angle)*depth*inset);
            }
            for(int row=0;row<3;row++)
                for(int side=0;side<8;side++)
                    Face(Ring(side,row),Ring((side+1)%8,row),Ring((side+1)%8,row+1),Ring(side,row+1),tile);
            Vector3 center = new Vector3(0,top,0);
            for(int side=0;side<8;side++)
                Face(center,Ring(side,3),Ring((side+1)%8,3),center,tile,true);
        }

        void Face(Vector3 a,Vector3 b,Vector3 c,Vector3 d,int tile,bool triangle=false)
        {
            int n=positions.Count;
            float x=(tile%4)*32, y=(tile/4)*32;
            positions.Add(a); positions.Add(b); positions.Add(c);
            uv.Add(new Vector2(x+2,y+2)/128); uv.Add(new Vector2(x+29,y+2)/128); uv.Add(new Vector2(x+29,y+29)/128);
            indices.Add(n); indices.Add(n+2); indices.Add(n+1);
            if (triangle) return;
            positions.Add(d);
            uv.Add(new Vector2(x+2,y+29)/128);
            indices.Add(n); indices.Add(n+3); indices.Add(n+2);
        }
    }

    private static MeshRenderer AddRenderer(GameObject target, Mesh mesh, Material material)
    {
        target.AddComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = target.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        return renderer;
    }

    private static T SaveAsset<T>(T value, string name) where T : UnityEngine.Object =>
        Store(value, name, "asset");

    private static Material SaveMaterial(Material value, string name) => Store(value, name, "mat");

    private static T Store<T>(T value, string name, string extension) where T : UnityEngine.Object
    {
        value.name = name;
        string path = $"{Output}/{name}.{extension}";
        var prior = AssetDatabase.LoadAssetAtPath<T>(path);
        if (!prior)
        {
            AssetDatabase.CreateAsset(value, path);
            return value;
        }
        if (prior is Mesh existingMesh && value is Mesh sourceMesh)
        {
            // Rebuild the native vertex/index buffers as well as the serialized data.
            existingMesh.Clear(false);
            existingMesh.CombineMeshes(new[] { new CombineInstance { mesh = sourceMesh } }, true, false);
            existingMesh.RecalculateBounds();
            existingMesh.UploadMeshData(false);
        }
        else
        {
            EditorUtility.CopySerialized(value, prior);
        }
        EditorUtility.SetDirty(prior);
        UnityEngine.Object.DestroyImmediate(value);
        return prior;
    }

    private static Texture2D BuildAtlas(int shrine, bool emission)
    {
        var atlas = new Texture2D(AtlasSize, AtlasSize, TextureFormat.RGBA32, false, false)
        {
            filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, anisoLevel = 0
        };
        var pixels = new Color32[AtlasSize * AtlasSize];
        for (int y = 0; y < AtlasSize; y++)
        for (int x = 0; x < AtlasSize; x++)
        {
            int tile = x / TileSize + 4 * (y / TileSize);
            int u = x % TileSize;
            int v = y % TileSize;
            bool glowing = (shrine == 0 && tile == 6) || (shrine == 1 && tile == 7) || (shrine == 2 && tile == 9);
            Color baseColor = Palette[tile];
            if (emission)
            {
                pixels[y * AtlasSize + x] = glowing ? (Color32)(baseColor * (shrine == 2 ? .62f : 1.5f)) :
                    new Color32(0, 0, 0, 255);
                continue;
            }

            var baseTile = (Color)Palette[tile];
            pixels[y * AtlasSize + x] = PaintSurface(shrine, tile, u, v, baseTile, glowing);
        }
        atlas.SetPixels32(pixels);
        atlas.Apply();
        return atlas;
    }

    private static Color32 PaintSurface(int shrine, int tile, int u, int v, Color color, bool glowing)
    {
        int seed = tile + shrine * 17;
        uint grain = Hash(u, v, seed);
        uint cluster = Hash(u / 3, v / 3, seed);
        float shade = .89f + (grain % 7) * .022f + (cluster % 5) * .035f;
        if (glowing)
            return color * (.88f + (cluster % 5) * .03f);
        if (tile is 0 or 1 or 12 or 13)
        {
            int course = v / 11;
            int blockX = (u + (course % 2) * 8) % 16;
            bool mortar = (v == 10 || v == 21 || blockX == 0 && v > 1 && v < 29) && tile == 13;
            int crack = 11 + (v / 4 + seed) % 5 + (v > 17 ? 2 : 0);
            if (mortar || (tile is 0 or 13 && u == crack && v is > 7 and < 27)) shade *= .55f;
            else if (blockX == 1 && tile == 13 || grain % 23 == 0) shade *= 1.25f;
            int mossEdge = 6 + (int)(Hash(u / 4, 0, seed) % 10);
            if (tile == 1 || (shrine is 0 or 2 && v < mossEdge && cluster % 7 < 5))
                color = Color.Lerp(color, new Color(.25f,.34f,.11f), tile == 1 ? .45f : .57f);
            if (shrine == 3 && tile is 12 or 13)
            {
                int drip = 13 + (int)(Hash(0, v / 5, seed) % 4);
                bool stain = v < 5 + cluster % 6 && u is > 6 and < 25 ||
                    Mathf.Abs(u - drip) <= 1 && v < 23 || grain % 53 == 0 && v < 20;
                if (stain) color = Color.Lerp(color, Palette[10], .82f);
            }
        }
        else if (tile is 2 or 3 or 5)
        {
            int grainX = u + (v / 9 + seed) % 3;
            uint stripe = Hash(grainX, v / 16, seed);
            shade *= stripe % 6 == 0 ? .47f : stripe % 4 == 0 ? 1.32f : .86f + stripe % 4 * .12f;
            if (u is > 6 and < 9 && v is > 14 and < 22) shade *= .58f;
        }
        else if (tile == 4)
        {
            shade *= .77f + .26f * Mathf.Sin((u + v) * .079f);
            if (cluster % 7 == 0) shade *= .74f;
        }
        else if (tile is 8 or 14 && shrine == 3 && v < 22 && u <= 14 + cluster % 7)
        {
            color = Color.Lerp(color, Palette[10], .84f);
        }
        else if (tile is 10 or 15)
        {
            shade *= cluster % 6 < 2 ? .61f : 1.14f;
        }
        color *= shade;
        color.a = 1f;
        return color;
    }

    private static Material BuildEffect(Shader shader, string name, Color tint, bool flame)
    {
        var material = new Material(shader) { enableInstancing = true };
        material.SetTexture("_BaseMap", SaveAsset(BuildEffectTexture(flame), name + "_Mask"));
        material.SetColor("_Tint", tint);
        material.SetFloat("_Flow", flame ? 1f : 0f);
        if (flame) material.EnableKeyword("_SHRINE_FLAME");
        return SaveMaterial(material, name);
    }

    private static Texture2D BuildEffectTexture(bool flame)
    {
        var texture = new Texture2D(AtlasSize, AtlasSize, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, anisoLevel = 0
        };
        var pixels = new Color32[AtlasSize * AtlasSize];
        for (int y = 0; y < AtlasSize; y++)
        for (int x = 0; x < AtlasSize; x++)
        {
            float alpha = flame ? FlameAlpha(x, y) : RuneRingAlpha(x, y);
            pixels[y * AtlasSize + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(alpha * 255f));
        }
        texture.SetPixels32(pixels);
        texture.Apply();
        return texture;
    }

    private static float RuneRingAlpha(int x, int y)
    {
        float dx = x - 63.5f, dy = y - 63.5f;
        float radius = Mathf.Sqrt(dx * dx + dy * dy);
        if (radius is >= 60f and < 62f or >= 48f and < 50f) return 1f;
        if (radius is >= 50f and < 59f)
        {
            float segment = (Mathf.Atan2(dy, dx) / (Mathf.PI * 2f) + .5f) * 24f;
            int u = (int)((segment - Mathf.Floor(segment)) * 11f), v = (int)radius - 51;
            int glyph = Mathf.FloorToInt(segment) % 4;
            if (u is >= 3 and <= 7 && v is >= 0 and <= 6)
            {
                bool stroke = glyph switch
                {
                    0 => u == 3 || v == 6 || v == 3 && u < 6,
                    1 => u == 3 || u == 7 || v == u - 3,
                    2 => u == 5 || v == 4 && u > 4 || v == 2 && u < 6,
                    _ => v == u - 2 || v == 8 - u || u == 7
                };
                if (stroke) return .94f;
            }
        }
        return radius is >= 46f and < 63f ? .10f : 0f;
    }

    private static float FlameAlpha(int x, int y)
    {
        float u = x / 127f, v = y / 127f;
        float envelope = Mathf.Sin(u * Mathf.PI);
        float tongue = .18f + .48f * Mathf.Pow(Mathf.Abs(Mathf.Sin(u * 27f + .25f)), 2.7f);
        tongue += .21f * Mathf.Pow(Mathf.Max(0f, Mathf.Sin(u * 44f)), 2f);
        float height = tongue * Mathf.Pow(envelope, .55f);
        if (v >= height || height <= .001f) return 0f;
        float taper = Mathf.Clamp01((height-v) * 12f);
        float baseFade = Mathf.Min(1f, v * 38f);
        return Mathf.Clamp01(envelope * taper * baseFade * (.52f + Hash(x/3,y/3,13) % 5 * .08f));
    }

    private static Mesh BuildEffectMesh(bool flame)
    {
        if (!flame) return BuildRuneRingMesh();
        const int quads = 7;
        var vertices = new Vector3[quads * 4];
        var uv = new Vector2[vertices.Length];
        var indices = new int[quads * 6];
        for (int i = 0; i < quads; i++)
        {
            int v = i * 4, t = i * 6;
            float angle = i * Mathf.PI * 2f / quads;
            var radial = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
            var across = new Vector3(-radial.z, 0f, radial.x) * .34f;
            var center = radial * (.55f + .065f * (i % 2)) + Vector3.up * (.095f + .07f * (i % 3));
            var rise = Vector3.up * (.71f + .14f * (i % 3));
            vertices[v] = center - across;
            vertices[v+1] = center + across;
            vertices[v+2] = center + across + rise;
            vertices[v+3] = center - across + rise;
            uv[v] = Vector2.zero;
            uv[v+1] = Vector2.right;
            uv[v+2] = Vector2.one;
            uv[v+3] = Vector2.up;
            indices[t] = v;
            indices[t+1] = v+2;
            indices[t+2] = v+1;
            indices[t+3] = v;
            indices[t+4] = v+3;
            indices[t+5] = v+2;
        }
        var mesh = new Mesh { vertices = vertices, uv = uv, triangles = indices };
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    private static Mesh BuildRuneRingMesh()
    {
        const int segments = 48;
        const float inner = 45f, outer = 64f;
        // Include a texel of padding around the painted radius 46–63 band.
        const float metersPerTexel = ChargeRadius / 62f;
        var vertices = new Vector3[segments * 2];
        var uv = new Vector2[vertices.Length];
        var indices = new int[segments * 6];
        for (int i = 0; i < segments; i++)
        {
            float angle = i * (2f * Mathf.PI / segments);
            var ray = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            int vertex = i * 2;
            AddVertex(vertex, ray * inner);
            AddVertex(vertex + 1, ray * outer);
            int next = ((i + 1) % segments) * 2;
            int face = i * 6;
            indices[face] = vertex;
            indices[face + 1] = next;
            indices[face + 2] = vertex + 1;
            indices[face + 3] = vertex + 1;
            indices[face + 4] = next;
            indices[face + 5] = next + 1;
        }
        var mesh = new Mesh { vertices = vertices, uv = uv, triangles = indices };
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;

        void AddVertex(int index, Vector2 texelOffset)
        {
            vertices[index] = new Vector3(texelOffset.x * metersPerTexel, .026f, texelOffset.y * metersPerTexel);
            uv[index] = Vector2.one * .5f + texelOffset / AtlasSize;
        }
    }


    private static uint Hash(int x, int y, int seed)
    {
        unchecked
        {
            uint hash = (uint)(x * 73856093 ^ y * 19349663 ^ seed * 83492791);
            hash ^= hash >> 13;
            return hash * 1274126177u;
        }
    }

}
