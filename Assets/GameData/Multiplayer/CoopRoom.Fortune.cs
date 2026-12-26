using Unity.Collections;
using UnityEngine;

namespace MiningSimulator.Ores
{
    internal sealed partial class CoopRoom
    {
        internal bool FortunePeer => joined && !absent && !disposed && !Away;
        // Reliable ordered transport. Only the authority may issue a result or resume.
        // 0 request layout, 1 use, 2 spin, 3 read complete, 4 resume, 5 layout/history.
        internal bool SendFortune(int op,int id,int code=0)
        {
            if(!FortunePeer || !Begin(Msg.Fortune,out var w))return false;
            w.WriteByte((byte)op);
            w.WriteInt(id);
            w.WriteInt(code);
            if(op==5)
            {
                var f=FortuneRun.Current;
                for(int i=0;i<6;i++)
                {
                    var p=f.points[i];
                    w.WriteFloat(p.x); w.WriteFloat(p.y); w.WriteFloat(p.z);
                    w.WriteInt(f.Book.rolls[i]);
                }
            }
            return driver.EndSend(w)>=0;
        }

        void ReceiveFortune(ref DataStreamReader r)
        {
            var f=FortuneRun.Current;
            if(!f || r.Length<10)return;
            int op=r.ReadByte(),id=r.ReadInt(),code=r.ReadInt();
            if(authority && op==0)
            {
                if(f.ready)SendFortune(5,f.active);
                return;
            }
            if(!authority && op==5 && r.Length==106 && f.active<0)
            {
                for(int i=0;i<6;i++)
                {
                    var p=new Vector3(r.ReadFloat(),r.ReadFloat(),r.ReadFloat());
                    int roll=r.ReadInt();
                    if(!(p.sqrMagnitude<25000000f))return;
                    f.points[i]=p;
                    if(i!=id && roll>0)f.Apply(i,roll);
                    if(i==id)code=roll;
                }
                f.Install();
                if(id>=0 && id<6)f.Begin(id,code);
                return;
            }
            if((uint)id>=6 || r.Length!=10)return;
            if(authority)
            {
                if(op==1 && alive && lastPose>0 && (remote-f.points[id]).sqrMagnitude<20)f.Roll(id);
                else if(op==3)f.GuestDone(id);
            }
            else if(op==2)f.Begin(id,code);
            else if(op==4)f.Release(id);
        }
    }
}
