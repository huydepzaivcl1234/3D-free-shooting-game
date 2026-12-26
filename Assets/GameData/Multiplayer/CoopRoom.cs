using System;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;
using Unity.Collections;
using Unity.Networking.Transport;
using Unity.Networking.Transport.Relay;
using Unity.Networking.Transport.Utilities;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Relay;
using Unity.Services.Relay.Models;
using UnityEngine;
using UnityEngine.SceneManagement;
using NetEvent = Unity.Networking.Transport.NetworkEvent;

namespace MiningSimulator.Ores
{
    // Internet sessions and local discovery share the same two-player protocol.
    // The invite is never a server address. Local discovery accepts only replies
    // for this room; guests send no profile, filesystem paths or account tokens.
    internal sealed partial class CoopRoom : MonoBehaviour
    {
        internal static CoopRoom Current { get; private set; }
        internal static bool Playing => Current && Current.started;
        internal static bool Guest => Playing && !Current.authority;
        internal static float HostileHealthScale => Playing && !Current.absent ? 2f : 1f;
        internal static int Seed => Current.seed;
        internal bool Connected => joined;
        internal string Code { get; private set; }
        internal string Status { get; private set; }
        internal bool Failed { get; private set; }
        internal bool host, started;
        bool joined, disposed, previousBackground, online, waitingForReady;
        int seed;
        float nextDiscovery, expires, nextBackup, lastPump;
        NetworkDriver backup;
        NetworkPipeline backupPipe;
        NetworkDriver driver;
        NetworkConnection peer;
        NetworkPipeline reliable;
        UdpClient discovery;
        GameMainMenu menu;
        const ushort Port = 41268;
        const int Version = 0x4A53010B;
        const char Prefix = '9';
        enum Msg : byte { Hello=1, Welcome, Ready, Start, Pose, Crowd, Hit, Death, Drop, Bye, Chest, Away, Return, Accepted, Finish, Fortune }
        static float Now => Time.realtimeSinceStartup;

        // Session identifiers are uppercase alphanumeric. A leading base-36 one
        // preserves zeroes; prefix distinguishes the result from six-digit LAN codes.
        internal static string Digits(string key)
        {
            if (string.IsNullOrEmpty(key) || key.Length > 11) throw new FormatException();
            ulong n=1;
            foreach(char c in key.ToUpperInvariant())
            {
                int v=c>='A' && c<='Z'?c-'A'+10:c>='0'&&c<='9'?c-'0':-1;
                if(v<0) throw new FormatException();
                n=checked(n*36+(uint)v);
            }
            return Prefix+n.ToString(CultureInfo.InvariantCulture);
        }

        internal static string Decode(string digits)
        {
            if(string.IsNullOrEmpty(digits)||digits.Length>20||digits[0]!=Prefix||
               !ulong.TryParse(digits.Substring(1), NumberStyles.None, CultureInfo.InvariantCulture,out var n))
                throw new FormatException();
            string key="";
            while(n>1){key="0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ"[(int)(n%36)]+key;n/=36;}
            if(n!=1||Digits(key)!=digits) throw new FormatException();
            return key;
        }

        internal static CoopRoom Open(GameMainMenu owner, bool internet, string invite=null, GameSaveStore previous=null)
        {
            if(Current) Current.Close();
            var room=new GameObject("Co-op room").AddComponent<CoopRoom>();
            DontDestroyOnLoad(room.gameObject);
            Current=room;
            room.menu=owner;
            room.LocalName=SavedName;
            room.authority=room.host=invite==null;
            room.online=internet;
            room.previousBackground=Application.runInBackground;
            Application.runInBackground=true;
            room.seed=Guid.NewGuid().GetHashCode() & int.MaxValue;
            room.Status="ROOM_CONNECTING";
            room.parked=previous;
            room.probing=previous!=null;
            room.expires=Now+(room.probing?(internet?22:5):35);
            room.Connect(invite);
            return room;
        }

        async void Connect(string invite)
        {
            try
            {
                if(!online)
                {
                    Code=invite??new System.Random(Guid.NewGuid().GetHashCode()).Next(100000,1000000).ToString(CultureInfo.InvariantCulture);
                    if(Code.Length!=6||!int.TryParse(Code, NumberStyles.None,CultureInfo.InvariantCulture,out _)) throw new FormatException();
                    discovery=new UdpClient(AddressFamily.InterNetwork);
                    discovery.EnableBroadcast=true;
                    discovery.Client.Bind(new IPEndPoint(IPAddress.Any,host?Port:0));
                    if(host){StartDriver(default,default);Status="ROOM_WAIT";expires=0;}
                    return;
                }
                var key=host?null:Decode(invite);
                if(UnityServices.State!=ServicesInitializationState.Initialized)
                    await UnityServices.InitializeAsync();
                if(disposed)return;
                if(!AuthenticationService.Instance.IsSignedIn)
                    await AuthenticationService.Instance.SignInAnonymouslyAsync();
                if(disposed)return;
                if(host)
                {
                    var allocation=await RelayService.Instance.CreateAllocationAsync(1);
                    if(disposed)return;
                    StartDriver(allocation.ToRelayServerData("dtls"),default);
                    var join=await RelayService.Instance.GetJoinCodeAsync(allocation.AllocationId);
                    if(disposed)return;
                    Code=Digits(join);
                }
                else
                {
                    // Keep a listener on the other machine so a departing host can return.
                    var reserve=await RelayService.Instance.CreateAllocationAsync(1);
                    if(disposed)return;
                    backup=CreateDriver(reserve.ToRelayServerData("dtls"),true,out backupPipe);
                    var alternate=await RelayService.Instance.GetJoinCodeAsync(reserve.AllocationId);
                    if(disposed)return;
                    alternateCode=Digits(alternate);
                    var allocation=await RelayService.Instance.JoinAllocationAsync(key);
                    if(disposed)return;
                    Code=invite;
                    var relay=allocation.ToRelayServerData("dtls");
                    StartDriver(relay,relay.Endpoint);
                }
                if(host&&!joined){Status="ROOM_WAIT";expires=0;}
            }
            catch(Exception e)
            {
                if(disposed)return;
                if(probing){Close();return;}
                Debug.LogWarning("Co-op connection: "+e.GetType().Name);
                Fail(e is FormatException?"ROOM_INVALID":online?"ROOM_ONLINE_ERROR":"ROOM_LAN_ERROR");
            }
        }

        void StartDriver(RelayServerData relay,NetworkEndpoint endpoint)
        {
            driver=CreateDriver(relay,host,out reliable);
            if(!host)peer=driver.Connect(endpoint);
        }

        NetworkDriver CreateDriver(RelayServerData relay,bool listen,out NetworkPipeline pipe)
        {
            var settings=new NetworkSettings(Allocator.Temp);
            settings.WithNetworkConfigParameters(disconnectTimeoutMS:10000,heartbeatTimeoutMS:1000);
            if(online)settings.WithRelayParameters(ref relay);
            var transport=NetworkDriver.Create(settings);
            settings.Dispose();
            pipe=transport.CreatePipeline(typeof(ReliableSequencedPipelineStage));
            if(transport.Bind(NetworkEndpoint.AnyIpv4)!=0 || (listen && transport.Listen()!=0))
            {
                transport.Dispose();
                throw new InvalidOperationException("Cannot open transport");
            }
            return transport;
        }

        void Discover()
        {
            if(discovery==null||joined)return;
            if(!host&&Now>=nextDiscovery)
            {
                nextDiscovery=Now+.8f;
                byte[] request=System.Text.Encoding.ASCII.GetBytes("JS1?"+Code);
                discovery.Send(request,request.Length,new IPEndPoint(IPAddress.Loopback,Port));
                discovery.Send(request,request.Length,new IPEndPoint(IPAddress.Broadcast,Port));
            }
            for(int i=0;i<12&&discovery.Available>0;i++)
            {
                IPEndPoint from=null;
                byte[] bytes=discovery.Receive(ref from);
                if(bytes.Length<10||bytes.Length>16)continue;
                string msg=System.Text.Encoding.ASCII.GetString(bytes);
                if(host&&msg=="JS1?"+Code)
                {
                    byte[] reply=System.Text.Encoding.ASCII.GetBytes("JS1!"+Code+":"+driver.GetLocalEndpoint().Port);
                    discovery.Send(reply,reply.Length,from);
                }
                else if(!host&&msg.StartsWith("JS1!"+Code+":",StringComparison.Ordinal)&&
                    ushort.TryParse(msg.Substring(11),out var port)&&port>0)
                {
                    discovery.Dispose();discovery=null;
                    StartDriver(default,NetworkEndpoint.Parse(from.Address.ToString(),port));
                    break;
                }
            }
        }

        bool Begin(Msg kind,out DataStreamWriter w,bool ordered=true)
        {
            w=default;
            if(!driver.IsCreated||!peer.IsCreated||driver.BeginSend(ordered?reliable:NetworkPipeline.Null,peer,out w)!=0)return false;
            w.WriteByte((byte)kind);
            return true;
        }

        void Update()
        {
            if(disposed)return;
            CheckpointIfDue();
            try
            {
                // A suspended application can wake up with a timed-out Relay route.
                // Discard the old peer before pumping queued gameplay into that route.
                float gap=Now-lastPump;
                lastPump=Now;
                if(gap>=10f && started && joined && !absent && !MenuSceneHandoff.InTransition && lastPose>0)
                {
                    if(online)
                    {
                        // Neither local allocation was kept alive during suspension.
                        // Only the machine that stayed online has a reusable route.
                        joined=false;
                        peer=default;
                        if(driver.IsCreated)driver.Dispose();
                        if(backup.IsCreated)backup.Dispose();
                        driver=backup=default;
                        PartnerLeft();
                    }
                    else Fail("ROOM_LOST");
                    return;
                }
                if(backup.IsCreated && Now>=nextBackup){backup.ScheduleUpdate().Complete();nextBackup=Now+.2f;}
                if(expires>0&&Now>expires){Fail("ROOM_TIMEOUT");return;}
                Discover();
                if(!driver.IsCreated)return;
                driver.ScheduleUpdate().Complete();
                if(host)
                {
                    NetworkConnection incoming;
                    while((incoming=driver.Accept()).IsCreated)
                    {
                        if(peer.IsCreated)driver.Disconnect(incoming);
                        else {peer=incoming;expires=Now+12;}
                    }
                }
                if(!peer.IsCreated)return;
                for(int i=0;i<256&&!disposed;i++)
                {
                    var evt=driver.PopEventForConnection(peer,out var r);
                    if(evt==NetEvent.Type.Empty)break;
                    if(evt==NetEvent.Type.Disconnect){Fail("ROOM_LOST");return;}
                    if(evt==NetEvent.Type.Connect&&!host&&Begin(Msg.Hello,out var hello))
                    {
                        hello.WriteInt(Version);hello.WriteInt(online?0:int.Parse(Code,CultureInfo.InvariantCulture));WriteHandshake(ref hello);WriteName(ref hello);driver.EndSend(hello);
                    }
                    if(evt!=NetEvent.Type.Data||r.Length==0)continue;
                    var kind=(Msg)r.ReadByte();
                    if(kind==Msg.Hello&&host&&!joined&&r.Length>9)
                    {
                        if(r.ReadInt()!=Version||r.ReadInt()!=(online?0:int.Parse(Code,CultureInfo.InvariantCulture)) || !ReadHandshake(ref r) || !ReadName(ref r,33))
                        {driver.Disconnect(peer);peer=default;expires=0;continue;}
                        if(Begin(Msg.Welcome,out var welcome)){welcome.WriteInt(seed);WriteSecret(ref welcome);WriteName(ref welcome);driver.EndSend(welcome);Join();}
                    }
                    else if(kind==Msg.Welcome&&!host&&!joined&&r.Length>5)
                    {
                        if(r.Length<=21){Fail("ROOM_INVALID");return;}
                        seed=r.ReadInt();ReadSecret(ref r);
                        if (!ReadName(ref r,21)) { Fail("ROOM_INVALID"); return; }
                        Join();
                        if(Begin(Msg.Ready,out var ready))driver.EndSend(ready);
                    }
                    else if(kind==Msg.Ready&&host&&joined)waitingForReady=false;
                    else if(kind==Msg.Start&&!host&&joined&&!started&&!Away)StartRun();
                    else if(kind==Msg.Bye){Fail("ROOM_LOST");return;}
                    else if(joined&&Control(kind))continue;
                    else if(started&&!absent)Receive(kind,ref r);
                }
                if(started&&!absent&&!disposed)Sync();
            }
            catch(Exception ex){Debug.LogException(ex);Fail("ROOM_LOST");}
        }

        void Join()
        {
            discovery?.Dispose();discovery=null;
            joined=true;waitingForReady=host;expires=0;Status="ROOM_READY";
            if(probing){probing=false;Away=true;Status=null;}
            if(started && absent){lastPoseSequence=0;if(GameSave.InRoom)SaveRoute();}
        }
        internal bool CanStart=>!disposed&&host&&joined&&!waitingForReady&&!started&&!Away;
        internal void Launch()
        {
            if(!CanStart||!Begin(Msg.Start,out var start))return;
            driver.EndSend(start);driver.ScheduleFlushSend().Complete();
            StartRun();
        }
        void StartRun()
        {
            started=true;Status="ROOM_LOADING";
            menu.Play();
            if(!MenuSceneHandoff.InTransition) Fail("ROOM_LOST");
        }
        void Fail(string key)
        {
            if(probing){Close();return;}
            if(started&&!ending)
            {
                ListenForReturn();
                PartnerLeft();
                return;
            }
            Status=key;Failed=true;
            DisposeRoom();
            if(Away) Close();
        }
        System.Collections.IEnumerator ReturnHome()
        {
            while(MenuSceneHandoff.InTransition) yield return null;
            // Keep guest authority until the gameplay scene is gone. Otherwise
            // a final local shot can create a second kill during the fade.
            if(SceneManager.GetActiveScene().path==MenuSceneHandoff.GameplayScenePath &&
                MenuSceneHandoff.ReturnToMenu(_=>Close())) yield break;
            Close();
        }
        internal void Close(){DisposeRoom();if(Current==this)Current=null;Destroy(gameObject);}
        void DisposeRoom()
        {
            if(disposed)return;
            disposed=true;
            if(joined&&peer.IsCreated&&driver.IsCreated&&driver.GetConnectionState(peer)==NetworkConnection.State.Connected&&Begin(Msg.Bye,out var bye)){driver.EndSend(bye);driver.ScheduleFlushSend().Complete();}
            if(driver.IsCreated)driver.Dispose();
            discovery?.Dispose();discovery=null;
            if(backup.IsCreated)backup.Dispose();
            Application.runInBackground=previousBackground;
            if(avatar)Destroy(avatar);
        }
        void OnDestroy(){HideDecision();DisposeRoom();if(Current==this)Current=null;}
        void OnApplicationQuit(){if(started && GameSave.InRoom)GameSaveHost.SaveBeforeLeavingRun();DisposeRoom();}
    }
}
