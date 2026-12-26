using System.Collections.Generic;
using Unity.Collections;
using UnityEngine;
using Unity.Mathematics;

namespace MiningSimulator.Ores
{
    internal sealed partial class HordeDataWorld
    {
        internal bool IsSharedEnemy(int i) => affiliations[i]==0 && !variants[i].IsPersonalEncounter();

        internal void WriteEnemy(ref DataStreamWriter w,int i)
        {
            w.WriteInt(handles[i].index);
            w.WriteInt(handles[i].generation);
            w.WriteUShort((ushort)speciesIds[i]);
            w.WriteUShort((ushort)levels[i]);
            w.WriteByte((byte)variants[i]);
            w.WriteByte(ghostAppearances[i]);
            w.WriteFloat(scales[i]);
            w.WriteFloat(positions[i].x); w.WriteFloat(positions[i].y); w.WriteFloat(positions[i].z);
            w.WriteFloat(yaw[i]); w.WriteFloat(currentHPs[i]); w.WriteFloat(maxHPs[i]);
            int id=handles[i].index;
            var transition=barTransitions[id];
            var pending=pendingBars[id];
            // Transfer relative times because the machines have different clocks.
            w.WriteByte(barSlots[id]<0 ? (byte)255 : (byte)math.clamp((Time.time-transition.y)*84,0f,254f));
            w.WriteByte((byte)math.round(math.saturate(transition.x)*255f));
            w.WriteUShort((ushort)math.round(math.saturate(pending.pending/maxHPs[i])*65535f));
            w.WriteUShort((ushort)math.clamp((pending.due-Time.timeAsDouble)*1000,0,3000));
        }

        internal EnemyHandle ReadEnemy(ref DataStreamReader r, EnemyHandle local)
        {
            int id=r.ReadUShort(),level=r.ReadUShort();
            byte kind=r.ReadByte(),ghost=r.ReadByte();
            float size=r.ReadFloat();
            float3 p=new(r.ReadFloat(),r.ReadFloat(),r.ReadFloat());
            float facing=r.ReadFloat(),hp=r.ReadFloat(),max=r.ReadFloat();
            float age=r.ReadByte()/84f,ghostHp=r.ReadByte()/255f,pending=(r.ReadUShort()/65535f)*max,delay=r.ReadUShort()*.001f;
            if(delay>3.001f)return default;
            if(id>=species.Length||kind>5||!(size>0 && size<100 && hp>0 && hp<=max && max<float.MaxValue)
                ||!math.isfinite(facing)||!math.all(math.abs(p)<50000))return default;
            int i=Resolve(local);
            if(i<0)
            {
                local=Spawn(p,data:species[id],level:level,size:size,variant:(StageEnemyVariant)kind,ghostAppearance:ghost);
                i=Resolve(local);
                if(i<0)return default;
            }
            positions[i]=p; yaw[i]=facing;
            int slot=local.index;
            pendingBars[slot]=new PeriodicBarDamage {pending=pending,due=Time.timeAsDouble+delay};
            if(age>=HordeHealthBarRenderer.VisibleSeconds)RemoveHealthBar(slot);
            else
            {
                if(barSlots[slot]<0)
                {
                    barSlots[slot]=damagedBars.Length;
                    damagedBars.AddNoResize(slot);
                }
                barTransitions[slot]=new float2(math.saturate(ghostHp),Time.time-age);
            }
            if(species[id].skullBoss) skullHealth=hp;
            currentHPs[i]=hp; maxHPs[i]=max;
            dirty=true;
            return local;
        }
    }

    internal sealed partial class CoopRoom
    {
        internal float Elapsed { get; private set; }
        internal static bool HasPartner => Playing && Current.avatar && Current.alive;
        internal static float3 Partner => Current.remote;
        internal bool IsReturning => returning;
        internal GameObject PartnerAvatar => avatar;
        GameObject avatar;
        Animator animator, sender;
        static readonly int VelocityX = Animator.StringToHash("X_velocity");
        static readonly int VelocityY = Animator.StringToHash("Y_velocity");
        static readonly int Ground = Animator.StringToHash("Grounded");
        static readonly int Fall = Animator.StringToHash("Falling");
        static readonly int[] PoseStates = {
            Animator.StringToHash("Base Layer.Locomotion"),
            Animator.StringToHash("Base Layer.Jump"),
            Animator.StringToHash("Base Layer.Emote Hi")
        };
        float partnerX, partnerY, partnerPhase;
        byte poseFlags;
        int animatedPacket;

        void WriteMotion(Transform source, ref DataStreamWriter w)
        {
            if (!sender || sender.transform != source) sender = source.GetComponent<Animator>();
            var state = sender.IsInTransition(0) ? sender.GetNextAnimatorStateInfo(0) : sender.GetCurrentAnimatorStateInfo(0);
            int id = state.fullPathHash == PoseStates[1] ? 1 : state.fullPathHash == PoseStates[2] ? 2 : 0;
            w.WriteFloat(sender.GetFloat(VelocityX));
            w.WriteFloat(sender.GetFloat(VelocityY));
            w.WriteFloat(state.loop ? Mathf.Repeat(state.normalizedTime, 1) : Mathf.Clamp01(state.normalizedTime));
            w.WriteByte((byte)(id | (sender.GetBool(Ground) ? 4 : 0) | (sender.GetBool(Fall) ? 8 : 0)));
        }

        void ApplyMotion()
        {
            if (!animator || !animator.isActiveAndEnabled || animatedPacket == lastPoseSequence) return;
            animatedPacket = lastPoseSequence;
            animator.SetFloat(VelocityX, partnerX);
            animator.SetFloat(VelocityY, partnerY);
            // Physics can land one update before the sender's Animator leaves Jump.
            // Keep the replica in Jump until the pose stream switches states.
            int target = PoseStates[poseFlags & 3];
            animator.SetBool(Ground, target != PoseStates[1] && (poseFlags & 4) != 0);
            animator.SetBool(Fall, (poseFlags & 8) != 0);
            var state = animator.GetCurrentAnimatorStateInfo(0);
            // Advance between packets and correct only substantial drift.
            float drift = state.loop ? Mathf.Abs(Mathf.DeltaAngle(state.normalizedTime * 360, partnerPhase * 360)) / 360f
                                     : Mathf.Abs(Mathf.Clamp01(state.normalizedTime) - partnerPhase);
            if (state.fullPathHash != target || drift > .12f)
                animator.Play(target, 0, partnerPhase);
        }
        Vector3 remote;
        float heading, nextSync, lastPose, nextCleanup;
        bool alive,offset;
        int cursor, sequence, lastPoseSequence;
        const int Limit=NativeHordeRuntime.DefaultCapacity;
        struct Replica { internal EnemyHandle local, server; internal float seen; internal int packet; }
        readonly Replica[] replicas=new Replica[Limit];
        readonly Replica[] inverse=new Replica[Limit];
        readonly Queue<(EnemyHandle target,float amount)> hits=new();
        readonly Queue<(Vector3 p,float xp,float gold)> drops=new();
        readonly Queue<EnemyHandle> dead=new();

        internal void Reward(Vector3 p,float xp,float gold){ if(!absent)drops.Enqueue((p,xp,gold)); }
        internal void Death(EnemyHandle target){ if(!absent)dead.Enqueue(target); }
        internal float Hit(EnemyHandle target,float amount)
        {
            if(disposed||(uint)target.index>=Limit||hits.Count>=Limit)return 0;
            var item=inverse[target.index];
            if(item.local!=target||item.server.generation==0)return 0;
            hits.Enqueue((item.server,amount));
            return amount;
        }

        void Sync()
        {
            var rt=NativeHordeRuntime.ActiveRun;
            if(!rt||!rt.RoomPlayer||rt.Enemies==null||!rt.Zone)return;
            var player=rt.RoomPlayer;
            var world=rt.Enemies;
            if(returning)
            {
                if(MenuSceneHandoff.InTransition || RunCheckpoint.IsRestoring || Time.timeScale<=0)return;
                player.GrantRejoinGrace();
                returning=false;
            }
            SyncChests(rt);
            if(!authority&&!offset&&player.IsTargetable&&Time.timeScale>0)
            {
                offset=true;
                var p=player.transform.position+Vector3.right*1.6f;
                if(player.TryGetComponent<Rigidbody>(out var body))body.position=p;
                else player.transform.position=p;
            }
            if(lastPose>0)
            {
                if(!avatar)CreateAvatar(player.transform);
                var t=avatar.transform;
                float blend=FortuneRun.Rolling?0:1-Mathf.Exp(-Time.unscaledDeltaTime*18);
                var delta=remote-t.position;
                t.position=delta.sqrMagnitude>36?remote:t.position+delta*blend;
                t.rotation=Quaternion.Slerp(t.rotation,Quaternion.Euler(0,heading,0),blend);
                avatar.SetActive(alive && Now-lastPose<8);
                ApplyMotion();
            }
            // Pause gameplay sends while waiting for the remote heartbeat. Pose
            // packets continue so a short outage can recover on either side.
            if(Now<nextSync)return;
            nextSync=Now+.05f;
            sequence++;
            if(Begin(Msg.Pose,out var w,false))
            {
                var pos=player.transform.position;
                w.WriteInt(sequence);
                w.WriteFloat(pos.x);w.WriteFloat(pos.y);w.WriteFloat(pos.z);
                w.WriteFloat(player.transform.eulerAngles.y);
                w.WriteFloat(rt.Zone.SpawnElapsedSeconds);
                w.WriteFloat(player.Health);w.WriteFloat(player.MaxHealth);w.WriteInt(localSkin);
                w.WriteByte(player.IsTargetable?(byte)1:(byte)0);
                WriteMotion(player.transform, ref w);
                driver.EndSend(w);
            }
            if(lastPose>0 && Now-lastPose>2f)return;
            if(!authority && !FortuneRun.Rolling && Now>=nextCleanup)
            {
                nextCleanup=Now+.5f;
                for(int i=0;i<Limit;i++)
                {
                    ref var a=ref replicas[i];
                    if(a.local.generation!=0 && Now-a.seen>3){world.Despawn(a.local);a.local=default;}
                }
            }
            for(int n=0;n<8 && hits.Count>0 && Begin(Msg.Hit,out w);n++)
            {
                for(int i=0;i<80 && hits.Count>0;i++)
                {
                    var hit=hits.Dequeue();
                    w.WriteInt(hit.target.index);w.WriteInt(hit.target.generation);w.WriteFloat(hit.amount);
                }
                driver.EndSend(w);
            }
            if(!authority)return;
            for(int n=0;n<8&&dead.Count>0&&Begin(Msg.Death,out w);n++)
            {
                w.WriteInt(sequence);
                for(int i=0;i<120&&dead.Count>0;i++)
                {
                    var h=dead.Dequeue();w.WriteInt(h.index);w.WriteInt(h.generation);
                }
                driver.EndSend(w);
            }
            for(int n=0;n<6&&drops.Count>0&&Begin(Msg.Drop,out w);n++)
            {
                for(int i=0;i<50&&drops.Count>0;i++)
                {
                    var d=drops.Dequeue();
                    w.WriteFloat(d.p.x);w.WriteFloat(d.p.y);w.WriteFloat(d.p.z);
                    w.WriteFloat(d.xp);w.WriteFloat(d.gold);
                }
                driver.EndSend(w);
            }
            int left=world.Count;
            for(int n=0;n<12&&left>0&&Begin(Msg.Crowd,out w,false);n++)
            {
                w.WriteInt(sequence);
                for(int i=0;i<21&&left>0;i++,left--)
                {
                    if(cursor>=world.Count)cursor=0;
                    if(world.IsSharedEnemy(cursor))world.WriteEnemy(ref w,cursor);
                    cursor++;
                }
                driver.EndSend(w);
            }
        }

        void Receive(Msg kind,ref DataStreamReader r)
        {
            if(kind==Msg.Fortune){ReceiveFortune(ref r);return;}
            if(kind==Msg.Chest && !authority) { ReceiveChest(ref r); return; }
            if(kind==Msg.Pose&&r.Length==51)
            {
                int packet=r.ReadInt();
                Vector3 pos=new(r.ReadFloat(),r.ReadFloat(),r.ReadFloat());
                float angle=r.ReadFloat(),clock=r.ReadFloat();
                if(packet<=lastPoseSequence||!(pos.sqrMagnitude<2500000000f && Mathf.Abs(angle)<361 && clock>=0 && clock<1e7f))return;
                float hp=r.ReadFloat(),max=r.ReadFloat();
                int skin=r.ReadInt();
                if(!(max>0 && max<float.MaxValue && hp>=0 && hp<=max))return;
                bool visible = r.ReadByte()!=0;
                float x = r.ReadFloat(), y = r.ReadFloat(), phase = r.ReadFloat();
                byte flags = r.ReadByte();
                if (!(Mathf.Abs(x)<=100 && Mathf.Abs(y)<=100 && phase>=0 && phase<=1) || (flags & 3)>=PoseStates.Length) return;
                partnerX=x;partnerY=y;partnerPhase=phase;poseFlags=flags;
                PartnerHealth=hp;PartnerMax=max;
                if(remoteSkin!=skin){remoteSkin=skin;ApplyAppearance();}
                UpdateBar();
                lastPoseSequence=packet;
                remote=pos;heading=angle;alive=visible;lastPose=Now;
                if(!authority)Elapsed=clock;
                return;
            }
            var rt=NativeHordeRuntime.ActiveRun;
            if(!rt||rt.Enemies==null||!rt.RoomPlayer||!rt.Zone)return;
            var world=rt.Enemies;
            if(authority&&kind==Msg.Hit&&(r.Length-1)%12==0)
            {
                for(int i=1;i<r.Length;i+=12)
                {
                    var h=new EnemyHandle(r.ReadInt(),r.ReadInt());
                    float damage=r.ReadFloat();
                    if((uint)h.index>=world.Capacity||!(damage>0&&damage<1e9f)||!alive)continue;
                    int index=world.Resolve(h);
                    if(index>=0 && world.IsSharedEnemy(index) && math.distancesq(world.positions[index],(float3)remote)<150*150)
                        world.Damage(h,damage,CombatDamageType.True,null,float3.zero,abilityProc:true);
                }
            }
            if(authority)return;
            if(kind==Msg.Drop&&(r.Length-1)%20==0)
            {
                for(int i=1;i<r.Length;i+=20)
                {
                    Vector3 p=new(r.ReadFloat(),r.ReadFloat(),r.ReadFloat());
                    float xp=r.ReadFloat(),gold=r.ReadFloat();
                    if(p.sqrMagnitude<2500000000f&&xp>=0&&xp<1e9f&&gold>=0&&gold<1e9f)rt.Zone.RoomDrop(p,xp,gold);
                }
            }
            if(kind!=Msg.Crowd&&kind!=Msg.Death)return;
            int stride=kind==Msg.Crowd?48:8;
            if(r.Length<5||(r.Length-5)%stride!=0)return;
            int tick=r.ReadInt();
            bool frozen=FortuneRun.Rolling;
            for(int i=5;i<r.Length;i+=stride)
            {
                var h=new EnemyHandle(r.ReadInt(),r.ReadInt());
                if((uint)h.index>=Limit||h.generation==0)return;
                ref var a=ref replicas[h.index];
                if(tick<a.packet || (tick==a.packet && (kind==Msg.Death || a.server==h)))
                {
                    for(int skip=8;skip<stride;skip++)r.ReadByte();
                    continue;
                }
                if(kind==Msg.Death && a.server!=h && a.server.generation>h.generation)continue;
                // Keep the guest's visible handles and transforms fixed throughout the spin.
                // Live snapshots still renew the timeout. Death or reuse expires the old
                // handle for the first cleanup after resume, even if no more packets arrive.
                if(frozen)
                {
                    a.packet=tick;
                    a.seen=kind==Msg.Crowd && a.server==h ? Now : float.NegativeInfinity;
                    for(int skip=8;skip<stride;skip++)r.ReadByte();
                    continue;
                }
                if(a.server!=h||kind==Msg.Death)
                {
                    if(a.local.generation!=0)world.Despawn(a.local);
                    a.local=default;
                }
                a.packet=tick;a.server=h;a.seen=Now;
                if(kind==Msg.Death)continue;
                a.local=world.ReadEnemy(ref r,a.local);
                if(a.local.generation!=0)inverse[a.local.index]=a;
            }
        }

        // Copy visual components only. A network partner must never own a local
        // controller, inventory, listener, save authority or physics body.
        static bool IsAvatarMesh(Renderer mesh)
        {
            // Projectiles are simulated and drawn by their owner. Only damage crosses
            // the network. Do not capture attached shots or muzzle effects on join.
            return mesh.enabled && !mesh.GetComponentInParent<LocalCourier>() && !mesh.GetComponentInParent<ProjectilePoolMember>() &&
                mesh.GetComponentInParent<IPooledProjectile>() == null &&
                !mesh.GetComponentInParent<ParticleSystem>() && !mesh.GetComponentInParent<TrailRenderer>();
        }

        void CreateAvatar(Transform source)
        {
            avatar=new GameObject("Co-op partner");
            CreateNameTag();
            var root=avatar.transform;
            root.position=remote;
            root.localScale=source.lossyScale;
            var map=new Dictionary<Transform,Transform>{{source,root}};
            Transform Copy(Transform t)
            {
                if(!t||!t.IsChildOf(source))return null;
                if(map.TryGetValue(t,out var found))return found;
                var parent=Copy(t.parent);
                var child=new GameObject(t.name).transform;
                child.SetParent(parent,false);
                child.SetLocalPositionAndRotation(t.localPosition,t.localRotation);
                child.localScale=t.localScale;
                map[t]=child;
                return child;
            }
            var scout = source.GetComponentInChildren<ScoutPose>();
            if (scout)
                foreach (var bone in source.Find("CapsuleBoyRig").GetComponentsInChildren<Transform>(true)) Copy(bone);
            foreach(var skin in source.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                if(!IsAvatarMesh(skin)||!skin.sharedMesh || skin.GetComponentInParent<ScoutPose>())continue;
                var renderer=Copy(skin.transform).gameObject.AddComponent<SkinnedMeshRenderer>();
                renderer.sharedMesh=skin.sharedMesh;
                renderer.sharedMaterials=skin.sharedMaterials;
                renderer.rootBone=Copy(skin.rootBone);
                renderer.bones=System.Array.ConvertAll(skin.bones,Copy);
                renderer.localBounds=skin.localBounds;
            }
            foreach(var mesh in source.GetComponentsInChildren<MeshRenderer>())
            {
                if(!IsAvatarMesh(mesh)||!mesh.TryGetComponent<MeshFilter>(out var filter)||!filter.sharedMesh)continue;
                var obj=Copy(mesh.transform).gameObject;
                obj.AddComponent<MeshFilter>().sharedMesh=filter.sharedMesh;
                obj.AddComponent<MeshRenderer>().sharedMaterials=mesh.sharedMaterials;
            }
            if(source.TryGetComponent<Animator>(out var local)&&local.runtimeAnimatorController)
            {
                animator=avatar.AddComponent<Animator>();
                animator.avatar=local.avatar;
                animator.runtimeAnimatorController=local.runtimeAnimatorController;
                animator.applyRootMotion=false;
                animator.SetBool("Grounded",true);
            }
            if (scout) ScoutPose.Attach(root);
            ApplyAppearance();
            CreateBar();
        }
    }
}
