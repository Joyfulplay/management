using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Security.Cryptography;
using System.Buffers.Binary;
namespace TimeFlow.Core;

public sealed class LanServer:IDisposable
{
    public const int Port=43851;
    readonly CancellationTokenSource stop=new();
    readonly TcpListener listener;
    readonly UdpClient? udp;
    readonly byte[] key;
    readonly Func<Dictionary<string,long>,Task<Delta>> read;
    readonly Func<Delta,Task<int>> merge;
    static readonly byte[] Probe="TimeFlow/LAN/1"u8.ToArray();
    public static bool Local(IPAddress ip)
    {
        var b=ip.GetAddressBytes();
        return b.Length==4 && (b[0] is 10 or 127 || b[0]==192&&b[1]==168 || b[0]==172&&b[1] is >=16 and <=31);
    }
    public LanServer(byte[] key,Func<Dictionary<string,long>,Task<Delta>> read,Func<Delta,Task<int>> merge,bool test=false)
    {
        this.key=key;this.read=read;this.merge=merge;
        listener=new(test?IPAddress.Loopback:IPAddress.Any,Port);
        listener.Start(8);
        if(!test){
            try{udp=new UdpClient(Port);_=Discover(stop.Token);}
            catch(SocketException){/* Manual IP remains usable. */}
        }
        _=Serve(stop.Token);
    }
    async Task Discover(CancellationToken token)
    {
        while(!token.IsCancellationRequested){
            try{
                var m=await udp!.ReceiveAsync(token).ConfigureAwait(false);
                if(Local(m.RemoteEndPoint.Address)&&m.Buffer.SequenceEqual(Probe))
                    await udp.SendAsync(Probe,m.RemoteEndPoint,token).ConfigureAwait(false);
            }catch(OperationCanceledException){return;}
            catch(ObjectDisposedException){return;}
            catch(SocketException){await Task.Delay(500);}
        }
    }
    async Task Serve(CancellationToken token)
    {
        while(!token.IsCancellationRequested)
        {
            try{
                using var socket=await listener.AcceptTcpClientAsync(token).ConfigureAwait(false);
                if(!Local(((IPEndPoint)socket.Client.RemoteEndPoint!).Address))continue;
                using var timeout=CancellationTokenSource.CreateLinkedTokenSource(token);
                timeout.CancelAfter(TimeSpan.FromSeconds(15));
                await ExchangeAsync(socket.GetStream(),timeout.Token).ConfigureAwait(false);
            }catch(Exception ex) when(ex is not OutOfMemoryException){
                if(!token.IsCancellationRequested)await Task.Delay(150);
            }
        }
    }
    async Task ExchangeAsync(NetworkStream stream,CancellationToken ct)
    {
        var challenge=RandomNumberGenerator.GetBytes(24);
        await stream.WriteAsync(challenge,ct);
        using var cipher=new AesGcm(key,16);
        async Task<T> Receive<T>(byte step)
        {
            var header=new byte[4];
            await stream.ReadExactlyAsync(header,ct);
            int len=BinaryPrimitives.ReadInt32BigEndian(header);
            if(len is <29 or >16777216)throw new InvalidDataException();
            var frame=new byte[len];
            await stream.ReadExactlyAsync(frame,ct);
            byte[] clear=new byte[len-28];
            cipher.Decrypt(frame.AsSpan(0,12),frame.AsSpan(12,len-28),frame.AsSpan(len-16),clear,[..challenge,step]);
            return JsonSerializer.Deserialize<T>(clear)??throw new InvalidDataException();
        }
        async Task Send<T>(T value,byte step)
        {
            byte[] data=JsonSerializer.SerializeToUtf8Bytes(value);
            if(data.Length>16777188)throw new InvalidDataException();
            byte[] frame=new byte[data.Length+32];
            BinaryPrimitives.WriteInt32BigEndian(frame,frame.Length-4);
            RandomNumberGenerator.Fill(frame.AsSpan(4,12));
            cipher.Encrypt(frame.AsSpan(4,12),data,frame.AsSpan(16,data.Length),frame.AsSpan(16+data.Length),[..challenge,step]);
            await stream.WriteAsync(frame,ct);
        }
        var index=await Receive<Dictionary<string,long>>(1);
        var reply=await read(index);
        await Send(reply,2);
        var changes=await Receive<Delta>(3);
        ct.ThrowIfCancellationRequested();
        var accepted=await merge(changes);
        await Send(new {Accepted=accepted},4);
    }
    public void Dispose(){stop.Cancel();listener.Stop();udp?.Dispose();}
}
