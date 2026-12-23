using System.Collections.Generic;
using Unity.Collections;
using UnityEngine;

namespace MiningSimulator.Ores
{
    internal sealed partial class CoopRoom
    {
        // Only the original placement travels over the reliable channel. Opening,
        // reserving, moving and delivering a chest all belong to the local profile.
        readonly Queue<(int slot, Vector3 point, bool shiny)> outgoingChests = new();
        readonly Dictionary<int,(Vector3 point,bool shiny)> layout = new();
        readonly Queue<Vector3> pendingFreeChests = new();

        internal void ShareChest(int slot, Vector3 point, bool shiny)
        {
            if (slot >= 0) layout[slot]=(point,shiny);
            if (authority && !absent && !disposed) outgoingChests.Enqueue((slot,point,shiny));
        }

        internal bool TryChest(int slot, out Vector3 point, out bool shiny)
        {
            bool ready = layout.TryGetValue(slot, out var entry);
            point = entry.point;
            shiny = entry.shiny;
            return ready;
        }

        void ReceiveChest(ref DataStreamReader r)
        {
            if (r.Length != 18) return;
            int slot = r.ReadInt();
            Vector3 point = new(r.ReadFloat(),r.ReadFloat(),r.ReadFloat());
            bool shiny = r.ReadByte() != 0;
            if (!(point.sqrMagnitude < 2500000000f)) return;
            if (slot >= 0 && slot < 50) layout.TryAdd(slot,(point,shiny));
            else if (slot == -1 && pendingFreeChests.Count < 1024) pendingFreeChests.Enqueue(point);
        }

        void SyncChests(NativeHordeRuntime run)
        {
            if (!authority)
            {
                for (int i=0; i<8 && pendingFreeChests.Count>0; i++)
                {
                    if (!run.Zone.RoomChest(pendingFreeChests.Peek())) break;
                    pendingFreeChests.Dequeue();
                }
                return;
            }
            for (int i=0; i<4 && outgoingChests.Count>0 && Begin(Msg.Chest,out var w); i++)
            {
                var chest = outgoingChests.Peek();
                w.WriteInt(chest.slot);
                w.WriteFloat(chest.point.x);
                w.WriteFloat(chest.point.y);
                w.WriteFloat(chest.point.z);
                w.WriteByte(chest.shiny ? (byte)1 : (byte)0);
                if (driver.EndSend(w) < 0) break;
                outgoingChests.Dequeue();
            }
        }
    }
}