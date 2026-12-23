using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace MiningSimulator.Ores
{
    public sealed partial class MenuForestStage
    {
        private static readonly int Clock = Shader.PropertyToID("_Clock");
        private Mesh landscape, lanterns;
        private Material landscapePaint, glowPaint;

        private void DressClearing()
        {
            var random = new System.Random(741);
            float Range(float low, float high) => Mathf.Lerp(low, high, (float)random.NextDouble());
            var points = new List<Vector3>();
            var colors = new List<Color>();
            var indices = new List<int>();
            var data = new List<Vector4>();

            void Triangle(Vector3 a, Vector3 b, Vector3 c, Color tint)
            {
                int start = points.Count;
                points.Add(a); points.Add(b); points.Add(c);
                colors.Add(tint); colors.Add(tint); colors.Add(tint);
                indices.Add(start); indices.Add(start + 1); indices.Add(start + 2);
            }

            Mesh Batch(string name, Material paint)
            {
                var mesh = new Mesh { name = name };
                mesh.SetVertices(points);
                mesh.SetColors(colors);
                if (data.Count != 0) mesh.SetUVs(0, data);
                mesh.SetTriangles(indices, 0);
                mesh.bounds = new Bounds(mesh.bounds.center, mesh.bounds.size + Vector3.one);
                mesh.UploadMeshData(true);
                var node = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
                node.layer = gameObject.layer;
                node.transform.SetParent(transform, false);
                node.GetComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = node.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = paint;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                points.Clear(); indices.Clear(); colors.Clear();
                return mesh;
            }

            // Transparent vertex color selects the distant sky in the opaque scenery pass.
            Triangle(new(-42,-2,24), new(42,-2,24), new(42,18,24), Color.clear);
            Triangle(new(-42,-2,24), new(42,18,24), new(-42,18,24), Color.clear);

            for (int i = 0; i < 350; ++i)
            {
                float z = Range(-3.55f, 10f);
                float x = Range(-7f, 7f);
                float trail = Mathf.Min(0, z - 2f) * .34f;
                if (Mathf.Abs(x - trail) < 1.25f || z > 5f && z < 7.4f) continue;
                if (z < .6f && Mathf.Abs(x - 2.65f) < 1.36f) continue;
                var foot = new Vector3(x, .018f, z);
                float height = Range(.065f, .26f);
                // Cirrus reeds are baked in the menu prefab. Advance the original random sequence
                // so the authored flower positions and the firefly timing are unchanged.
                for (int draw = 0; draw < 30; draw++) random.NextDouble();
                if (i % 3 != 0) continue;
                var petal = i % 2 == 0 ? new Color(.97f,.47f,.075f) : new Color(.39f,.32f,.86f);
                for (int j = 0; j < 3; j++)
                {
                    var bloom = foot + new Vector3(Range(-.14f,.14f),height*Range(.8f,1.25f),Range(-.1f,.1f));
                    float w = Range(.025f,.054f);
                    var side = Vector3.right * w;
                    var up = Vector3.up * w;
                    Triangle(bloom-side, bloom+up, bloom+side, petal);
                    Triangle(bloom-side, bloom-up, bloom+side, petal * .56f);
                }
            }
            landscapePaint = new Material(Resources.Load<Shader>("MosswoodTwilight"));
            landscape = Batch("Moonlit hills and meadow", landscapePaint);

            void LightCard(Vector3 p, float radius, Color tint, bool moving, int mode = 0)
            {
                float phase = Range(0, 40);
                int start = points.Count;
                for(int i=0;i<4;i++)
                {
                    float x = i == 0 || i == 3 ? -1 : 1;
                    float y = i < 2 ? -1 : 1;
                    var offset = mode == 2 ? new Vector3(x*1.48f,0,y*.86f) :
                        mode == 3 ? new Vector3(x*6f,y,0) : new Vector3(x,y,0);
                    points.Add(p + offset*radius);
                    colors.Add(tint);
                    data.Add(new Vector4(x,y,phase,moving ? 1 : mode));
                }
                indices.Add(start); indices.Add(start+1); indices.Add(start+2);
                indices.Add(start); indices.Add(start+2); indices.Add(start+3);
            }

            // Ground contact and mist share the firefly batch.
            LightCard(Vector3.zero,1,Color.black,false,2);
            LightCard(new Vector3(0,.77f,9),1.42f,new Color(.039f,.092f,.12f),false,3);
            LightCard(new Vector3(0,1.42f,15),2.1f,new Color(.064f,.12f,.17f),false,3);
            for(int i=0;i<85;i++)
                LightCard(new Vector3(Range(-7,7), Range(.22f,3.3f), Range(.85f,11.8f)),
                    Range(.085f,.24f), i%4==0 ? new Color(.14f,.93f,.89f) : new Color(1,.66f,.12f), true);
            glowPaint = new Material(Resources.Load<Shader>("MosswoodLights"));
            lanterns = Batch("Fireflies and low mist", glowPaint);
        }

        private void ReleaseClearing()
        {
            Destroy(landscape); Destroy(lanterns);
            Destroy(landscapePaint); Destroy(glowPaint);
        }
    }
}
