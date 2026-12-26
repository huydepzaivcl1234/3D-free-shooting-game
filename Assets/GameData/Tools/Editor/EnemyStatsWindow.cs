using System;
using System.Collections.Generic;
using System.Linq;
using MiningSimulator.Ores;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace JustSurvival.EditorTools
{
    // Only edits the existing asset; no copy, runtime table, or changes to game balance on open.
    public sealed partial class EnemyStatsWindow : EditorWindow
    {
        const string Menu = "Game Data/Enemy Stats";
        const string Sheet = "Assets/GameData/Tools/Editor/EnemyStatsWindow.uss";
        const string ContextMenu = "Assets/Game Data/Edit Enemy Stats";
        const string AppearanceMenu = "Game Data/Enemy Appearance";
        [SerializeField] bool appearance;
        [SerializeField] ScriptableObject selected;
        [SerializeField] string query = "";
        enum Family { All, Species, Boss, Horde, Rules }
        [SerializeField] Family filter;
        [SerializeField] bool advanced;
        readonly List<ScriptableObject> assets = new();
        readonly HashSet<string> quick = new();
        SerializedObject data;
        ScrollView list, form;
        VisualElement detail;
        Label count, status;
        Button save;
        static bool Supported(Object target) => target is MonsterRewardData rewards && !rewards.lootProfileOnly
            || target is GodBossData || target is FoeBossData || target is SkullBossData
            || target is HordeSpeciesData || target is MonsterSpawnSettings;
        static Family Group(Object target) => target is MonsterRewardData ? Family.Species : target is HordeSpeciesData ? Family.Horde
            : target is MonsterSpawnSettings ? Family.Rules : Family.Boss;
        static string FamilyName(Family group) => group switch {
            Family.Species => "Quái", Family.Boss => "Boss", Family.Horde => "Hình thể", Family.Rules => "Quy tắc", _ => "Tất cả" };
        static string Title(Object obj)
        {
            if (obj is MonsterSpawnSettings) return "Quy tắc Survival";
            string title = obj.name;
            foreach (var suffix in new[]{"Rewards", "Combat", "Settings", "Data"})
                if (title.EndsWith(suffix, StringComparison.Ordinal)) { title = title.Substring(0, title.Length-suffix.Length); break; }
            if (title.StartsWith("Native ", StringComparison.Ordinal)) title = title.Substring(7);
            return ObjectNames.NicifyVariableName(title).Trim();
        }
        [MenuItem(Menu, false, 100)]
        public static void Open() => OpenMode(false);
        [MenuItem(AppearanceMenu, false, 101)]
        public static void OpenAppearance() => OpenMode(true);
        static void OpenMode(bool models)
        {
            var w=GetWindow<EnemyStatsWindow>();
            w.SwitchMode(models, Supported(Selection.activeObject)?(ScriptableObject)Selection.activeObject:w.selected);
            w.Show();
        }
        void SwitchMode(bool models, ScriptableObject target)
        {
            if(models!=appearance){appearance=models; filter=Family.All; advanced=false; query="";}
            selected=target;
            if(!appearance && selected is HordeSpeciesData h) selected=h.skullBoss?(ScriptableObject)h.skullBoss:h.rewards;
            CreateGUI();
        }
        [MenuItem(ContextMenu, true)] static bool CanOpenAsset() => Supported(Selection.activeObject);
        [MenuItem(ContextMenu, false, 2030)] static void OpenAsset() => Open();

        void OnEnable() { Undo.undoRedoPerformed += AfterUndo; }
        void OnDisable() { Undo.undoRedoPerformed -= AfterUndo; data?.Dispose(); data = null; }
        void AfterUndo() { if (detail != null) BuildDetail(); }
        static T Css<T>(T el, string cls) where T : VisualElement { el.AddToClassList(cls); return el; }
        static Label Text(string value, string cls) => Css(new Label(value), cls);
        static Button ActionButton(string text, Action action, string cls) => Css(new Button(action){text=text}, cls);
        public void CreateGUI()
        {
            titleContent = new GUIContent(appearance?"Enemy Appearance":"Enemy Stats"); minSize = new Vector2(650,390);
            var root = rootVisualElement; root.Clear(); root.AddToClassList("enemy-stats");
            root.EnableInClassList("light", !EditorGUIUtility.isProSkin);
            var sheet = AssetDatabase.LoadAssetAtPath<StyleSheet>(Sheet);
            if (sheet && !root.styleSheets.Contains(sheet)) root.styleSheets.Add(sheet);
            var head = Css(new VisualElement(), "head"); root.Add(head);
            var heading = Css(new VisualElement(),"grow"); head.Add(heading);
            heading.Add(Text("JUST SURVIVAL   /   GAME DATA", "eyebrow")); heading.Add(Text(appearance?"Hình thể quái":"Chỉ số quái", "title"));
            var mode=Css(new VisualElement(),"mode"); head.Add(mode);
            var numbers=ActionButton("Chỉ số",()=>SwitchMode(false,selected),"mode-btn");
            var models=ActionButton("Hình thể",()=>SwitchMode(true,selected),"mode-btn");
            numbers.EnableInClassList("mode-on",!appearance); models.EnableInClassList("mode-on",appearance);
            mode.Add(numbers); mode.Add(models);
            var refresh = ActionButton("Làm mới", Reload, "quiet"); refresh.tooltip="Tìm lại các asset GameData trong project."; head.Add(refresh);
            var body = Css(new VisualElement(),"body"); root.Add(body);
            var side = Css(new VisualElement(),"side"); body.Add(side);
            side.Add(Text("DANH SÁCH", "section-label"));
            var search = new ToolbarSearchField { name="enemy-search", tooltip="Tìm theo tên quái hoặc asset" }; search.SetValueWithoutNotify(query);
            search.RegisterValueChangedCallback(e => { query=e.newValue; BuildList(); }); side.Add(search);
            var families=appearance?new[]{Family.All,Family.Horde,Family.Boss}:new[]{Family.All,Family.Species,Family.Boss,Family.Rules};
            if(!families.Contains(filter)) filter=Family.All;
            var groups=families.Select(FamilyName).ToList();
            var filterUI = new PopupField<string>(groups,Array.IndexOf(families,filter)){name="enemy-filter"};
            filterUI.RegisterValueChangedCallback(e => { filter=families[groups.IndexOf(e.newValue)]; BuildList(); }); side.Add(filterUI);
            count = Text("", "muted"); side.Add(count);
            list = Css(new ScrollView { horizontalScrollerVisibility=ScrollerVisibility.Hidden },"list"); side.Add(list);
            detail=Css(new VisualElement(),"detail"); body.Add(detail); Reload();
        }
        void Reload()
        {
            string[] roots={"Assets/GameData"};
            var types = new List<Type> { typeof(MonsterRewardData), typeof(GodBossData), typeof(FoeBossData), typeof(SkullBossData), typeof(HordeSpeciesData), typeof(MonsterSpawnSettings) };
            types.AddRange(TypeCache.GetTypesDerivedFrom<MonsterRewardData>());
            var ids=new HashSet<string>();
            foreach(var t in types) ids.UnionWith(AssetDatabase.FindAssets("t:"+t.Name, roots));
            assets.Clear();
            foreach(string id in ids) {
                var obj=AssetDatabase.LoadMainAssetAtPath(AssetDatabase.GUIDToAssetPath(id)) as ScriptableObject;
                if(obj && Supported(obj)) assets.Add(obj);
            }
            assets.Sort((a,b)=> { int g=Group(a).CompareTo(Group(b)); return g!=0 ? g : string.Compare(Title(a),Title(b),StringComparison.OrdinalIgnoreCase); });
            if(appearance) selected=AppearanceFor(selected);
            if(!selected || !assets.Contains(selected) || appearance && !Listed(selected))
                selected=assets.FirstOrDefault(x=>Listed(x) && Title(x).StartsWith("Mushroom",StringComparison.Ordinal)) ?? assets.FirstOrDefault(Listed);
            BuildList(); BuildDetail();
        }
        void ShowAsset(ScriptableObject asset)
        {
            if(!asset || !Supported(asset))return;
            selected=asset;
            if(detail!=null) { BuildList(); BuildDetail(); }
        }
        void BuildList()
        {
            if(list==null)return;
            list.Clear(); int n=0; string q=(query??"").Trim();
            foreach(var a in assets) {
                if(!a || !Listed(a) || filter!=Family.All && Group(a)!=filter || q.Length!=0 && (a.name+" "+AppearanceTitle(a)+" "+FamilyName(Group(a))).IndexOf(q,StringComparison.OrdinalIgnoreCase)<0)continue;
                n++; var b=ActionButton("",()=>ShowAsset(a),"entry"); b.tooltip=AssetDatabase.GetAssetPath(a);
                b.EnableInClassList("chosen",a==selected);
                b.Add(Text(AppearanceTitle(a),"entry-name")); b.Add(Text(FamilyName(Group(a)),"badge")); list.Add(b);
            }
            count.text=n+" mục";
            if(n==0)list.Add(Text("Không có kết quả.", "note"));
        }
        void BuildDetail()
        {
            detail.Clear(); quick.Clear(); data?.Dispose(); data=null;
            if(!selected){ detail.Add(Text("Không tìm thấy dữ liệu quái trong Assets/GameData.", "note"));return; }
            data=new SerializedObject(selected); data.Update();
            var strip=Css(new VisualElement(),"strip"); detail.Add(strip);
            var info=Css(new VisualElement(),"grow"); strip.Add(info);
            info.Add(Text((!appearance && selected is HordeSpeciesData?"Chỉ số Horde":FamilyName(Group(selected))).ToUpperInvariant(),"eyebrow")); info.Add(Text(AppearanceTitle(selected),"asset-title"));
            var locate=ActionButton("Tìm asset",()=>{Selection.activeObject=selected; EditorGUIUtility.PingObject(selected);},"quiet"); strip.Add(locate);
            if(!appearance){
            var tabs=Css(new VisualElement(),"tabs"); detail.Add(tabs);
            var main=ActionButton("Chỉ số chính",()=>{advanced=false; BuildDetail();},"tab");
            var extra=ActionButton("Chỉ số khác",()=>{advanced=true; BuildDetail();},"tab");
            main.EnableInClassList("tab-on",!advanced); extra.EnableInClassList("tab-on",advanced);
            tabs.Add(main); tabs.Add(extra); }
            form=Css(new ScrollView { horizontalScrollerVisibility=ScrollerVisibility.Hidden },"form"); detail.Add(form);
            if(appearance) DrawAppearance();
            else {
            var caption=Text("Nhập 1k, 100m, 1.5b…   ·   Enter để áp dụng   ·   Rê chuột xem số đầy đủ", "hint"); form.Add(caption);
            if(selected is MonsterRewardData)
            {
                var skull=assets.OfType<HordeSpeciesData>().FirstOrDefault(h=>h && h.rewards==selected && h.skullBoss);
                if(skull) Related("Skull Boss dùng máu, giáp và sát thương từ asset boss riêng.", "Mở Skull Boss", skull.skullBoss);
                if(selected.name.IndexOf("Ghost",StringComparison.OrdinalIgnoreCase)>=0)
                    Related("HP của các đợt ma được đặt theo màu ở Quy tắc Survival.", "Mở quy tắc", assets.OfType<MonsterSpawnSettings>().FirstOrDefault());
                Fields("Sinh lực","combat.maxHealth|Máu cơ bản","combat.regenAmount|Hồi máu mỗi lần","combat.regenInterval|Chu kỳ hồi (giây)");
                Fields("Tấn công & di chuyển","combat.damage|Sát thương cơ bản","combat.attackSpeed|Tốc đánh (×)","combat.attackCooldown|Hồi đòn (giây)","combat.moveSpeed|Tốc độ di chuyển","combat.attackRange|Tầm đánh","combat.detectionRange|Tầm phát hiện");
                Fields("Tăng trưởng & phòng thủ ngoài Horde","armor|Giáp (ngoài Horde)","magicResistance|Kháng phép (ngoài Horde)","armorPerLevel|Giáp mỗi cấp","magicResistancePerLevel|Kháng phép mỗi cấp","statGrowthPerLevel|Tăng chỉ số mỗi cấp");
                Fields("Phần thưởng cơ bản","experience|Kinh nghiệm","gold|Vàng");
                if(!advanced){
                    var horde=assets.OfType<HordeSpeciesData>().FirstOrDefault(h=>h && h.rewards==selected);
                    if(horde && !horde.skullBoss) Related("Horde có thông số di chuyển, phòng thủ riêng.", "Mở chỉ số Horde", horde);
                    form.Add(Text("Đây là chỉ số gốc; cấp, độ khó, quy tắc màn và biến thể boss có thể thay đổi giá trị trong trận.", "note"));
                }
            } else if(selected is GodBossData) {
                Fields("Sinh lực & phòng thủ","health|Máu cơ bản","armor|Giáp","magicResistance|Kháng phép");
                Fields("Tấn công & di chuyển","punch.damage|Sát thương đấm","swipe.damage|Sát thương quét","jumpDamage|Sát thương nhảy","walkSpeed|Tốc độ đi","runSpeed|Tốc độ chạy");
            } else if(selected is FoeBossData) {
                Fields("Sinh lực","startingHealth|Máu ban đầu","healthPerMinute|Máu tăng mỗi phút");
                Fields("Tấn công & di chuyển","rightDamage|Sát thương tay phải","rightDamagePerMinute|Sát thương tăng mỗi phút","comboAttackSpeed|Tốc độ combo (×)","moveSpeed|Tốc độ di chuyển");
            } else if(selected is SkullBossData) {
                Fields("Sinh lực & phòng thủ","health|Máu cơ bản","armor|Giáp","magicResistance|Kháng phép");
                Fields("Tấn công & di chuyển","physicalDamage|Sát thương vật lý","magicDamage|Sát thương phép","attackSpeed|Tốc đánh","attackRange|Tầm đánh","initialSpeed|Tốc độ ban đầu","speedPerSecond|Tăng tốc mỗi giây");
            } else if(selected is HordeSpeciesData) {
                Fields("Di chuyển Horde","climbSpeed|Tốc độ leo","maxStackHeight|Độ cao chồng tối đa","separationStrength|Lực tách đàn");
                Fields("Phòng thủ Horde","startingArmor|Giáp khởi đầu","startingMagicResistance|Kháng phép khởi đầu");
                if(!advanced){
                    var s=(HordeSpeciesData)selected;
                    Related("Máu và sát thương được đọc từ dữ liệu chiến đấu, không nằm trong mô hình đàn.", "Mở chỉ số chiến đấu", s.skullBoss?(ScriptableObject)s.skullBoss:s.rewards);
                    form.Add(Text("Quái mặt đất thông thường có thể dùng phòng thủ chung theo độ khó ở Quy tắc Survival.", "note"));
                }
            } else if(selected is MonsterSpawnSettings) {
                Fields("Máu gốc theo đợt ma","ghost.whiteHealth|Ma trắng","ghost.blackHealth|Ma đen","ghost.redHealth|Ma đỏ","ghost.goldHealth|Ma vàng");
                Fields("Quái thường & tinh anh","ordinaryBaseDefense|Phòng thủ cơ bản","ordinaryDefensePerDifficultyPoint|Phòng thủ theo độ khó","ordinaryHealthAtStageEnd|Máu cuối màn (×)","eliteHealthMultiplier|Máu tinh anh (×)","eliteStats|Chỉ số tinh anh (×)");
            }
            if(advanced) DrawOtherStats();
            }
            var foot=Css(new VisualElement(),"foot"); detail.Add(foot);
            status=Text("", "status"); foot.Add(status);
            save=ActionButton("Lưu asset",()=>{ if(!selected || !AssetDatabase.Contains(selected))return; AssetDatabase.SaveAssetIfDirty(selected); RefreshStatus(); }, "save"); foot.Add(save); RefreshStatus();
        }
        void Related(string message,string action,ScriptableObject target)
        {
            var note=Css(new VisualElement(),"notice"); note.Add(Text(message,"note"));
            if(target)note.Add(ActionButton(action,()=>ShowAsset(target),"link"));
            form.Add(note);
        }
        void Fields(string title, params string[] specs)
        {
            VisualElement card=null;
            foreach(var spec in specs) {
                var parts=spec.Split('|'); var prop=data.FindProperty(parts[0]); if(prop==null)continue;
                quick.Add(parts[0]); if(advanced && !appearance)continue;
                if(card==null) { card=Css(new VisualElement(),"card"); form.Add(card); card.Add(Text(title,"card-title")); }
                DrawNumber(card, prop, parts[1]);
            }
        }
        void DrawOtherStats()
        {
            form.Add(Text("Các trường số khác của asset. Mở Inspector để sửa tham chiếu, danh sách hoặc màu.", "note"));
            var sections=new Dictionary<string,Foldout>(); var it=data.GetIterator(); bool descend=true;
            while(it.NextVisible(descend))
            {
                descend=it.propertyType==SerializedPropertyType.Generic && !it.isArray;
                if((it.propertyType!=SerializedPropertyType.Integer && it.propertyType!=SerializedPropertyType.Float) || quick.Contains(it.propertyPath) || IsAppearanceNumber(selected,it.propertyPath))continue;
                string path=it.propertyPath;
                int at=path.LastIndexOf('.');
                string group=at<0?"Chỉ số riêng":ObjectNames.NicifyVariableName(path.Substring(0,at)).Replace(".", " / ");
                if(!sections.TryGetValue(group,out var fold)){
                    sections[group]=fold=Css(new Foldout{text=group,value=false},"other"); form.Add(fold);
                }
                DrawNumber(fold,it.Copy(),it.displayName);
            }
            if(sections.Count==0) form.Add(Text("Không có trường số bổ sung.", "note"));
        }
        void DrawNumber(VisualElement host, SerializedProperty prop, string title)
        {
            string path=prop.propertyPath, help=prop.tooltip; var owner=selected;
            var field=new TextField(title){ name="stat-"+path, isDelayed=true, tooltip=string.IsNullOrEmpty(help)?path:help+"\n"+path };
            field.AddToClassList("number"); host.Add(field);
            var exact=Text("","exact"); host.Add(exact);
            void ShowStored(SerializedProperty p){
                var compact=EnemyStatNumber.EditText(p); var full=EnemyStatNumber.FullText(p);
                field.SetValueWithoutNotify(compact); field.tooltip=(string.IsNullOrEmpty(help)?path:help+"\n"+path)+"\nGiá trị: "+full;
                exact.text=full; exact.style.display=compact!=full?DisplayStyle.Flex:DisplayStyle.None;
            }
            ShowStored(prop);
            var error=Text("","error"); error.style.display=DisplayStyle.None; host.Add(error);
            field.RegisterValueChangedCallback(e=>{
                if(!owner || owner!=selected || data==null)return;
                data.Update(); var current=data.FindProperty(path); if(current==null)return;
                if(!EnemyStatNumber.TryAssign(current,e.newValue,out var msg) || path=="modelScale" && current.floatValue<=0){
                    data.Update(); if(string.IsNullOrEmpty(msg))msg="Tỉ lệ mô hình phải lớn hơn 0.";
                    error.text=msg; error.style.display=DisplayStyle.Flex; field.AddToClassList("invalid");return;
                }
                data.ApplyModifiedProperties(); ShowStored(current);
                field.RemoveFromClassList("invalid"); error.style.display=DisplayStyle.None; RefreshStatus();
            });
        }
        void RefreshStatus()
        {
            if(status==null || save==null || !selected)return;
            bool dirty=EditorUtility.IsDirty(selected);
            status.text=dirty?"Có thay đổi chưa lưu · Ctrl+Z để hoàn tác":"Đang xem dữ liệu gốc";
            save.SetEnabled(AssetDatabase.Contains(selected));
        }
    }
}
