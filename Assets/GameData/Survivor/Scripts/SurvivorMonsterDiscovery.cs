using UnityEngine;
using MiningSimulator.Ores;

namespace GameData.Player.Script
{
    // Preserve discovery flags for existing profiles, without baking meshes or opening a popup.
    public sealed class SurvivorMonsterDiscovery : MonoBehaviour
    {
        public static string DiscoveryKey(Object identity,bool boss)=>"Survivor.Discovery.v1/"+identity.name+"/"+(boss?"boss":"normal");
        public static void Remember(Object identity,bool boss=false)
        {
            if(!identity) return;
            var key=DiscoveryKey(identity,boss);
            if(GameSave.GetInt(key)==0) GameSave.SetInt(key,1);
        }
        public static void AnnouncePrefab(MushroomMonster prefab,MonsterSpawnEntry entry,bool elite=false) => Remember(prefab,elite);
        public static void Announce(MushroomMonster monster,MonsterSpawnEntry entry,bool boss) => Remember(entry?.prefab,boss);
        public static void Announce(Component monster,Object identity,string name,bool boss,bool elite=false) => Remember(identity,boss);
    }
}
