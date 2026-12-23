using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace Modern {
// SNMPv2c: GETNEXT for hrPrinterStatus; direct GETs at the returned hrDeviceIndex.
internal static class PrinterMib {
    static byte[] Ber(byte tag,params byte[][] parts){
        var body=parts.SelectMany(a=>a).ToArray();
        if(body.Length>127)throw new FormatException();
        return new[]{tag,(byte)body.Length}.Concat(body).ToArray();
    }
    sealed class Packet {
        readonly byte[] data;
        int offset;
        internal Packet(byte[] bytes){data=bytes;}
        internal byte[] Field(int tag){
            if(offset+2>data.Length||data[offset++]!=tag)throw new FormatException();
            int length=data[offset++];
            if(length>=128){
                int count=length-128;
                if(count<1||count>2||offset+count>data.Length)throw new FormatException();
                length=0;
                while(count-->0)length=length*256+data[offset++];
            }
            if(offset+length>data.Length)throw new FormatException();
            var bytes=new byte[length];Array.Copy(data,offset,bytes,0,length);offset+=length;
            return bytes;
        }
        internal Packet Child(int tag){return new Packet(Field(tag));}
    }
    static byte[] Request(UdpClient client,byte[] secret,byte[] oid,ref byte[] index,CancellationToken token){
        token.ThrowIfCancellationRequested();
        var id=Guid.NewGuid().ToByteArray().Take(4).ToArray();
        id[0]=(byte)(1+id[0]%127);
        var zero=Ber(2,new byte[]{0});
        bool next=index==null;
        var key=next?oid:oid.Concat(index).ToArray();
        var list=Ber(48,Ber(48,Ber(6,key),Ber(5)));
        var pdu=Ber((byte)(next?161:160),Ber(2,id),zero,zero,list);
        var bytes=Ber(48,Ber(2,new byte[]{1}),Ber(4,secret),pdu);
        client.Send(bytes,bytes.Length);
        IPEndPoint sender=null;
        var message=new Packet(client.Receive(ref sender)).Child(48);
        if(!message.Field(2).SequenceEqual(new byte[]{1})||!message.Field(4).SequenceEqual(secret))throw new FormatException();
        var reply=message.Child(162);
        if(!reply.Field(2).SequenceEqual(id)||!reply.Field(2).SequenceEqual(new byte[]{0}))throw new FormatException();
        reply.Field(2);
        var row=reply.Child(48).Child(48);
        var returned=row.Field(6);
        if(next){
            if(!returned.Take(oid.Length).SequenceEqual(oid)||returned.Length<=oid.Length||returned.Length>oid.Length+5)throw new FormatException();
            index=returned.Skip(oid.Length).ToArray();
        }else if(!returned.SequenceEqual(key))throw new FormatException();
        return row.Field(next?2:4);
    }
    internal static bool Read(NetworkPrinter p,string community,CancellationToken token,int port=161){
        if(String.IsNullOrEmpty(community))return false;
        var secret=Encoding.UTF8.GetBytes(community);
        using(var client=new UdpClient()){
            client.Client.ReceiveTimeout=850;
            byte[] index=null;
            try{
                client.Connect(IPAddress.Parse(p.Ip),port);
                var status=Request(client,secret,new byte[]{43,6,1,2,1,25,3,5,1,1},ref index,token);
                if(status.Length!=1||status[0]<1||status[0]>5)return false;
            }catch(SocketException){return false;}catch(FormatException){return false;}
            bool printer=false;
            foreach(byte column in new byte[]{17,16,3}){
                var oid=column==3?new byte[]{43,6,1,2,1,25,3,2,1,3}:new byte[]{43,6,1,2,1,43,5,1,1,column};
                try{
                    string value=Encoding.UTF8.GetString(Request(client,secret,oid,ref index,token)).Trim('\0',' ');
                    if(value=="")continue;
                    if(column==3)p.Model=value;
                    else{
                        printer=true;
                        if(column==17)p.Serial=value;else p.Model=value;
                    }
                }catch(SocketException){}catch(FormatException){}
            }
            return printer;
        }
    }
}
internal static class PrinterIpp {
    static void Attribute(List<byte> packet,byte tag,string name,string value){
        packet.Add(tag);
        foreach(var text in new[]{name,value}){
            packet.Add(0);packet.Add((byte)text.Length);
            packet.AddRange(Encoding.ASCII.GetBytes(text));
        }
    }
    static string Text(BinaryReader reader){
        int length=reader.ReadByte()*256+reader.ReadByte();
        if(length>8192)throw new InvalidDataException();
        var bytes=reader.ReadBytes(length);
        if(bytes.Length!=length)throw new EndOfStreamException();
        return Encoding.UTF8.GetString(bytes).Trim();
    }
    internal static bool Parse(BinaryReader reader,NetworkPrinter p){
        var header=reader.ReadBytes(8);
        if(header.Length!=8||header[0]<1||header[0]>2||header[2]!=0||header[4]+header[5]+header[6]!=0||header[7]!=1)return false;
        int group=0;
        bool hardware=false,printerGroup=false;
        for(int i=0;i<256;i++){
            int tag=reader.ReadByte();
            if(tag==3)return hardware&&!NetworkPrinter.Virtual(p.Model);
            if(tag<16){
                // Never combine fields from different queues on a print server.
                if(tag==4&&printerGroup)return false;
                if(tag==4)printerGroup=true;
                group=tag;continue;
            }
            string key=Text(reader),value=Text(reader);
            if(group!=4)continue;
            if(key=="printer-make-and-model"){
                if(NetworkPrinter.Virtual(value))return false;
                if(value!="")p.Model=value;
            }
            if(key!="printer-device-id"||tag!=68)continue;
            string maker="",model="",serial="";
            foreach(var field in value.Split(';')){
                var pair=field.Split(new[]{':'},2);
                if(pair.Length!=2)continue;
                var v=pair[1].Trim();
                switch(pair[0].Trim().ToUpperInvariant()){
                    case "MFG":case "MANUFACTURER":maker=v;break;
                    case "MDL":case "MODEL":model=v;break;
                    case "SN":case "SERN":case "SERIALNUMBER":case "SERIAL":serial=v;break;
                }
            }
            if(NetworkPrinter.Virtual(model)||NetworkPrinter.Virtual(maker))return false;
            if(maker!=""&&model!=""&&serial!=""&&!new[]{"UNKNOWN","N/A","NONE","-","0"}.Contains(serial,StringComparer.OrdinalIgnoreCase)){
                hardware=true;p.Manufacturer=maker;p.Serial=serial;
                if(p.Model=="")p.Model=model;
            }
        }
        return false;
    }
    internal static bool Read(NetworkPrinter p,CancellationToken token){
        string endpoint=p.Ip+":631/ipp/print";
        // Get-Printer-Attributes, request-id 1. Never send a print job.
        var data=new List<byte>{1,1,0,11,0,0,0,1,1};
        Attribute(data,71,"attributes-charset","utf-8");
        Attribute(data,72,"attributes-natural-language","en");
        Attribute(data,69,"printer-uri","ipp://"+endpoint);
        Attribute(data,68,"requested-attributes","printer-make-and-model");
        Attribute(data,68,"","printer-device-id");data.Add(3);
        var request=(HttpWebRequest)WebRequest.Create("http://"+endpoint);
        request.Proxy=null;request.AllowAutoRedirect=false;
        request.Method="POST";request.ContentType="application/ipp";request.ContentLength=data.Count;
        request.Timeout=request.ReadWriteTimeout=1600;
        using(var limit=CancellationTokenSource.CreateLinkedTokenSource(token))
        using(limit.Token.Register(request.Abort)){
            limit.CancelAfter(2200);
            try{
                using(var stream=request.GetRequestStream())stream.Write(data.ToArray(),0,data.Count);
                using(var response=request.GetResponse())
                using(var reader=new BinaryReader(response.GetResponseStream()))
                    return response.ContentType.StartsWith("application/ipp",StringComparison.OrdinalIgnoreCase)&&Parse(reader,p);
            }catch(WebException ex){if(ex.Response!=null)ex.Response.Close();}
            catch(IOException){}catch(InvalidDataException){}catch(ObjectDisposedException){}
        }
        return false;
    }
}
}
