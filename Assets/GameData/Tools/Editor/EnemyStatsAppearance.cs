using System;
using System.Linq;
using MiningSimulator.Ores;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using Object=UnityEngine.Object;

namespace JustSurvival.EditorTools
{
    public sealed partial class EnemyStatsWindow
    {
        // Visual changes never replace rewards, species identity, or gameplay references.
        bool Listed(ScriptableObject a) => a && (appearance?(a is HordeSpeciesData || a is GodBossData || a is FoeBossData):!(a is HordeSpeciesData));
        string AppearanceTitle(Object a) => appearance && a is HordeSpeciesData h && h.skullBoss ? Title(h.skullBoss) : Title(a);
        ScriptableObject AppearanceFor(ScriptableObject a)
        {
            if(a is SkullBossData skull) return skull.species;
            if(a is MonsterRewardData r) return assets.OfType<HordeSpeciesData>().FirstOrDefault(h=>h && h.rewards==r);
            return a;
        }
        static bool IsAppearanceNumber(Object a,string path) =>
            a is HordeSpeciesData && (path=="modelScale" || path=="height" || path=="radius")
            || a is GodBossData && path=="height";

        void DrawAppearance()
        {
            form.Add(Text("Thay mô hình, bộ VAT hoặc prefab riêng ở đây. Không đổi HP, sát thương, phần thưởng hay ID quái.", "hint"));
            if(selected is HordeSpeciesData species)
            {
                var visual=species.vat;
                var card=Css(new VisualElement(),"card"); form.Add(card);
                card.Add(Text("Mô hình đang dùng", "card-title"));
                if(visual && visual.mesh) Preview(card, visual.mesh, visual.name, visual.shader?visual.shader.name:"Shader mặc định");
                else card.Add(Text("Chưa có mô hình VAT hợp lệ.", "note"));
                DrawReference(card,"vat","Thay bộ mô hình VAT",typeof(HordeVatData),obj=>ValidateVat(species,obj as HordeVatData));
                card.Add(Text("Chọn một asset Horde VAT đã bake hoàn chỉnh (mesh + shader + dữ liệu animation). Không dùng trực tiếp file FBX. Tốc hoạt ảnh có thể thay đổi theo bộ VAT.", "note"));
                if(visual)card.Add(ActionButton("Mở asset VAT / mesh / material",()=>{Selection.activeObject=visual; EditorGUIUtility.PingObject(visual);},"link"));
                Fields("Kích thước hình thể","modelScale|Tỉ lệ mô hình");
                form.Add(Text("Kích thước va chạm bên dưới ảnh hưởng gameplay, không chỉ phần nhìn.", "notice"));
                Fields("Kích thước va chạm","height|Chiều cao","radius|Bán kính");
                var identity=Css(new VisualElement(),"card"); form.Add(identity);
                identity.Add(Text("Liên kết hiện có", "card-title"));
                identity.Add(Text("ID quái (chỉ đọc): "+species.prefabName, "note"));
                var reward=species.skullBoss?(ScriptableObject)species.skullBoss:species.rewards;
                if(reward)identity.Add(ActionButton("Mở chỉ số chiến đấu",()=>SwitchMode(false,reward),"link"));
                if(species.skullBoss) identity.Add(Text("Skull Boss cần bộ mesh có shader Skull và cấu trúc hàm phù hợp. Không thay bằng mô hình VAT thông thường.", "note"));
            }
            else if(selected is GodBossData god)
            {
                var card=Css(new VisualElement(),"card"); form.Add(card); card.Add(Text("Mô hình & prefab God Boss","card-title"));
                if(god.prefab)Preview(card,god.prefab.gameObject,god.prefab.name,"GodBossController");
                DrawReference(card,"prefab","Thay prefab boss",typeof(GodBossController),obj=>ValidatePrefab(obj,typeof(GodBossController)));
                if(god.prefab)card.Add(ActionButton("Mở prefab",()=>AssetDatabase.OpenAsset(god.prefab.gameObject),"link"));
                form.Add(Text("Chọn prefab có đúng GodBossController, cấu trúc rig và kỹ năng. Kiểm thử animation và hitbox sau khi thay.", "note"));
                Fields("Kích thước gameplay","height|Chiều cao boss");
            }
            else if(selected is FoeBossData foe)
            {
                var card=Css(new VisualElement(),"card"); form.Add(card); card.Add(Text("Mô hình & prefab Foe Boss","card-title"));
                if(foe.prefab)Preview(card,foe.prefab.gameObject,foe.prefab.name,"FoeBossController");
                DrawReference(card,"prefab","Thay prefab boss",typeof(FoeBossController),obj=>ValidatePrefab(obj,typeof(FoeBossController)));
                if(foe.prefab)card.Add(ActionButton("Mở prefab",()=>AssetDatabase.OpenAsset(foe.prefab.gameObject),"link"));
                form.Add(Text("Chọn prefab có đúng FoeBossController, cấu trúc rig và kỹ năng. Kiểm thử animation và hitbox sau khi thay.", "note"));
            }
        }

        static string ValidatePrefab(Object obj,Type controller)
        {
            if(!(obj is Component c) || !controller.IsInstanceOfType(c) || !EditorUtility.IsPersistent(c) || !PrefabUtility.IsPartOfPrefabAsset(c))
                return "Cần chọn một prefab asset có đúng "+controller.Name+".";
            if(c.transform.parent) return "Cần controller nằm ở gốc prefab.";
            return null;
        }
        static string ValidateVat(HordeSpeciesData species,HordeVatData v)
        {
            if(!v || !EditorUtility.IsPersistent(v) || !v.mesh || v.moveFrames<1 || v.attackFrames<0)
                return "Cần một Horde VAT có mesh và dữ liệu frame hợp lệ.";
            if(species.vat && v.shader!=species.vat.shader)
                return "Shader phải tương thích với bộ mô hình hiện tại (Skull / Horde).";
            if(species.vat && (v.attackFrames==0)!=(species.vat.attackFrames==0))
                return "Loại animation không phù hợp (tĩnh / có đòn đánh).";
            int materials=v.sourceMaterials is {Length:>0}?v.sourceMaterials.Length:1;
            if(materials!=v.mesh.subMeshCount) return "Số material không khớp submesh.";
            if(!species.skullBoss && (!v.positions || !v.normals || v.packedVertexWidth<=0 || v.rowsPerFrame<=0 ||
                v.positions.width<v.packedVertexWidth || v.normals.width<v.packedVertexWidth ||
                v.positions.height<(long)(v.moveFrames+(long)v.attackFrames)*v.rowsPerFrame ||
                v.normals.height<(long)(v.moveFrames+(long)v.attackFrames)*v.rowsPerFrame ||
                (long)v.packedVertexWidth*v.rowsPerFrame<v.mesh.vertexCount))
                return "Texture animation / packing không khớp mesh hoặc số frame.";
            return null;
        }
        static void Preview(VisualElement card,Object model,string title,string subtitle)
        {
            if(!model)return;
            var row=Css(new VisualElement(),"model-preview"); card.Add(row);
            var picture=Css(new Image{image=AssetPreview.GetMiniThumbnail(model),scaleMode=ScaleMode.ScaleToFit},"model-thumbnail");
            row.Add(picture);
            int attempts=0;
            picture.schedule.Execute(()=>{
                if(!model)return;
                var texture=AssetPreview.GetAssetPreview(model);
                if(texture)picture.image=texture;
                attempts++;
            }).Every(200).Until(()=>attempts>=10 || !model || picture.image==AssetPreview.GetAssetPreview(model) && picture.image);
            var info=Css(new VisualElement(),"grow"); row.Add(info);
            info.Add(Text(title,"asset-title")); info.Add(Text(subtitle,"note"));
        }
        void DrawReference(VisualElement host,string path,string title,Type type,Func<Object,string> validate)
        {
            var prop=data.FindProperty(path); if(prop==null)return;
            var owner=selected;
            var field=Css(new ObjectField(title){name="appearance-"+path,objectType=type,allowSceneObjects=false},"asset-ref");
            field.SetValueWithoutNotify(prop.objectReferenceValue); host.Add(field);
            var error=Text("","error"); error.style.display=DisplayStyle.None; host.Add(error);
            field.RegisterValueChangedCallback(e=>{
                if(!owner || selected!=owner || data==null)return;
                data.Update(); var current=data.FindProperty(path); if(current==null)return;
                string reason=validate(e.newValue);
                if(reason!=null){
                    field.SetValueWithoutNotify(current.objectReferenceValue);
                    error.text=reason; error.style.display=DisplayStyle.Flex; return;
                }
                current.objectReferenceValue=e.newValue; data.ApplyModifiedProperties();
                error.style.display=DisplayStyle.None; RefreshStatus();
                detail.schedule.Execute(()=>{if(selected==owner && appearance)BuildDetail();});
            });
        }
    }
}
