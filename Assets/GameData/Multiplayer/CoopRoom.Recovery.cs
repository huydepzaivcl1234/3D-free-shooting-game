using System;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using Unity.Collections;
using UnityEngine;

namespace MiningSimulator.Ores
{
    internal sealed partial class CoopRoom
    {
        const string Route="coop.return.v1", Secret="coop.secret";
        bool probing;
        string alternateCode;
        Guid secret=Guid.NewGuid();
        float nextCheckpoint;
        static string RecoveryPath => GameSave.Store.Path+".coop";

        internal static void Probe(GameMainMenu owner)
        {
            if(Current || GameSave.InRoom || string.IsNullOrEmpty(GameSave.Store.Path))return;
            string path=RecoveryPath;
            if(!File.Exists(path))return;
            var saved=new GameSaveStore(path);
            string invite=saved.Get(Route,"");
            if(!saved.Writable || invite.Length<6 || !Guid.TryParse(saved.Get(Secret,""),out var token))return;
            var room=Open(owner,invite.Length!=6,invite,saved);
            room.secret=token;
        }

        internal GameSaveStore NewRunStore()
        {
            var next=string.IsNullOrEmpty(GameSave.Store.Path)?new GameSaveStore():GameSaveStore.FreshRoom(RecoveryPath);
            SaveRoute(next);
            return next;
        }

        internal void Forget()
        {
            var saved=parked??(GameSave.InRoom?GameSave.Store:null);
            if(saved==null)return;
            saved.Delete(Route);
            saved.Delete(Secret);
            saved.Flush();
        }

        void SaveRoute(GameSaveStore saved=null)
        {
            saved??=GameSave.Store;
            saved.Set(Secret,secret.ToString("N"));
            saved.Set(Route,host && online ? alternateCode : Code);
            saved.Flush();
        }

        void CheckpointIfDue()
        {
            if(!started || !GameSave.InRoom || ending || MenuSceneHandoff.InTransition ||
                RunCheckpoint.IsRestoring || Now<nextCheckpoint)return;
            nextCheckpoint=Now+10;
            GameSaveHost.RequestCheckpoint();
        }

        void WriteSecret(ref DataStreamWriter writer)
        {
            foreach(byte b in secret.ToByteArray())writer.WriteByte(b);
        }
        static Guid ReadToken(ref DataStreamReader reader)
        {
            var bytes=new byte[16];
            for(int i=0;i<bytes.Length;i++)bytes[i]=reader.ReadByte();
            return new Guid(bytes);
        }
        void ReadSecret(ref DataStreamReader reader)=>secret=ReadToken(ref reader);
        void WriteHandshake(ref DataStreamWriter writer)
        {
            WriteSecret(ref writer);
            writer.WriteULong(online?ulong.Parse(alternateCode,CultureInfo.InvariantCulture):0);
        }
        bool ReadHandshake(ref DataStreamReader reader)
        {
            if(reader.Length<=33)return false;
            var token=ReadToken(ref reader);
            if(started && (!absent || token!=secret))return false;
            ulong reserve=reader.ReadULong();
            if(online && reserve==0)return false;
            alternateCode=reserve.ToString(CultureInfo.InvariantCulture);
            return true;
        }

        void ListenForReturn()
        {
            joined=false;
            requested=false;
            expires=0;
            if(peer.IsCreated && driver.IsCreated)driver.Disconnect(peer);
            peer=default;
            if(!host)
            {
                if(driver.IsCreated)driver.Dispose();
                host=true;
                if(online)
                {
                    driver=backup;reliable=backupPipe;backup=default;
                    Code=alternateCode;
                }
                else StartDriver(default,default);
            }
            if(!online && discovery==null)
            {
                var socket=new UdpClient(AddressFamily.InterNetwork);
                try
                {
                    socket.Client.Bind(new IPEndPoint(IPAddress.Any,Port));
                    discovery=socket;
                }
                catch(SocketException){socket.Dispose();}
            }
        }
    }
}
