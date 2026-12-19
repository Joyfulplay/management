package local.timeflow

import org.json.*
import java.io.*
import java.net.*
import java.security.SecureRandom
import java.time.LocalDate
import javax.crypto.Cipher
import javax.crypto.spec.*

private val entities=mapOf("round" to "Rounds","task" to "Tasks","review" to "Reviews","diary" to "Notes")
private fun JSONObject.mapAt(k:String)=optJSONObject(k)?:JSONObject().also{put(k,it)}
private fun JSONObject.namesList()=keys().asSequence().toList()

class Replica(private val state:JSONObject){
    private val versions=state.mapAt("lanVersions")
    private val seen=state.mapAt("lanSeen")
    private val rows=JSONObject()
    fun snapshot():JSONObject{
        for((kind,name) in entities)for(item in state.rows(name))rows.put(kind+"/"+item.key,item)
        for(kind in listOf("goal","desktopDay","phoneDay","rhythm")){
            val map=state.mapAt(if(kind=="goal") "goalHistory" else kind)
            for(id in map.namesList())rows.put("$kind/$id",map.getJSONObject(id))
        }
        for(key in versions.namesList())if(!rows.has(key)){versions.remove(key);seen.remove(key)}
        for(key in rows.namesList()){
            val value=rows.getJSONObject(key)
            val text=value.toString()
            if(seen.optString(key)!=text){
                val at=when{
                    key.startsWith("diary/")->value.ms("Edited")
                    key.startsWith("round/")->value.ms("End")
                    else->System.currentTimeMillis()
                }
                versions.put(key,maxOf(at*2+1,(versions.optLong(key)/2+1)*2+1))
                seen.put(key,text)
            }
        }
        return obj("Index" to versions,"Rows" to rows)
    }
    fun apply(reply:JSONObject):Int{
        snapshot()
        val index=reply.getJSONObject("Index")
        val changes=reply.getJSONObject("Rows")
        val pending=mutableListOf<()->Unit>()
        for(key in changes.namesList()){
            val stamp=index.getLong(key)
            if(stamp<=versions.optLong(key))continue
            require(stamp/2<=System.currentTimeMillis()+172800000L)
            val value=changes.getJSONObject(key)
            val kind=key.substringBefore('/')
            val id=key.substringAfter('/')
            val name=entities[kind]
            if(name!=null){
                require(id==value.key)
                val validation=obj("Version" to 1)
                for(m in modules)validation.put(m,JSONArray())
                validation.add(name,value)
                Model(JSONObject()).merge(validation.toString())
                if(state.optJSONObject("clock")?.key==id)continue
                pending.add{
                    val array=state.optJSONArray(name)?:JSONArray().also{state.put(name,it)}
                    val pos=(0 until array.length()).firstOrNull{array.getJSONObject(it).key==id}
                    if(pos==null)array.put(value)
                    else if(kind!="round"){
                        val old=array.getJSONObject(pos)
                        if(kind=="diary"&&old.optString("Body")!=value.optString("Body"))state.add("noteHistory",old)
                        array.put(pos,value)
                    }
                    seen.put(key,if(pos!=null)array.getJSONObject(pos).toString() else value.toString())
                }
            }else{
                when(kind){
                    "desktopDay"->{require(LocalDate.parse(id).toString()==value.getString("Day"));value.getJSONObject("Apps")}
                    "goal"->require(LocalDate.parse(id).toString()==value.getString("Day")&&value.getInt("Minutes") in 1..1440)
                    "rhythm"->require(id=="local"&&value.getInt("Cycle") in 1..20&&value.getInt("Short") in 1..180&&value.getInt("Long") in 1..180)
                    else->error("unsupported")
                }
                pending.add{
                    state.mapAt(if(kind=="goal") "goalHistory" else kind).put(id,value)
                    if(kind=="rhythm"){
                        state.put("every",value.getInt("Cycle")).put("short",value.getInt("Short")).put("long",value.getInt("Long"))
                            .put("auto",value.optBoolean("Auto")).put("notify",value.optBoolean("Notify",true)).put("sound",value.optBoolean("Sound",true))
                    }
                    seen.put(key,value.toString())
                }
            }
            pending.add{versions.put(key,stamp)}
        }
        pending.forEach{it()}
        return pending.size/2
    }
}

object Lan {
    const val port=43851
    private val random=SecureRandom()
    fun localIp(ip:String):Boolean{
        val b=ip.split(".").map{it.toIntOrNull()?:return false}
        return b.size==4&&b.all{it in 0..255}&&(b[0]==10||b[0]==192&&b[1]==168||b[0]==172&&b[1] in 16..31)
    }
    fun discover():Set<String>{
        val probe="TimeFlow/LAN/1".toByteArray()
        val found=mutableSetOf<String>()
        DatagramSocket().use{s->
            s.broadcast=true;s.soTimeout=650
            val addresses=NetworkInterface.getNetworkInterfaces().toList().flatMap{it.interfaceAddresses}.mapNotNull{it.broadcast}.toSet()
            for(a in addresses+InetAddress.getByName("255.255.255.255"))runCatching{s.send(DatagramPacket(probe,probe.size,a,port))}
            for(i in 0..12){
                val packet=DatagramPacket(ByteArray(64),64)
                try{s.receive(packet)}catch(_:SocketTimeoutException){break}
                val ip=packet.address.hostAddress?:continue
                if(localIp(ip)&&packet.data.copyOf(packet.length).contentEquals(probe))found.add(ip)
            }
        }
        return found
    }
    fun sync(host:String,code:String,local:JSONObject,test:Boolean=false):JSONObject{
        require(localIp(host)||test&&host=="127.0.0.1")
        require(code.matches(Regex("[0-9a-fA-F]{32}")))
        val key=SecretKeySpec(code.chunked(2).map{it.toInt(16).toByte()}.toByteArray(),"AES")
        Socket().use{s->
            s.connect(InetSocketAddress(host,port),2500);s.soTimeout=14000
            val input=DataInputStream(s.getInputStream())
            val output=DataOutputStream(s.getOutputStream())
            val challenge=ByteArray(24).also{input.readFully(it)}
            fun send(data:JSONObject,step:Byte){
                val iv=ByteArray(12).also{random.nextBytes(it)}
                val c=Cipher.getInstance("AES/GCM/NoPadding")
                c.init(Cipher.ENCRYPT_MODE,key,GCMParameterSpec(128,iv))
                c.updateAAD(challenge+step)
                val encrypted=c.doFinal(data.toString().toByteArray())
                require(encrypted.size<=16777204)
                output.writeInt(12+encrypted.size);output.write(iv);output.write(encrypted);output.flush()
            }
            fun read(step:Byte):JSONObject{
                val length=input.readInt()
                require(length in 29..16777216)
                val iv=ByteArray(12).also{input.readFully(it)}
                val body=ByteArray(length-12).also{input.readFully(it)}
                val c=Cipher.getInstance("AES/GCM/NoPadding")
                c.init(Cipher.DECRYPT_MODE,key,GCMParameterSpec(128,iv))
                c.updateAAD(challenge+step)
                return JSONObject(String(c.doFinal(body),Charsets.UTF_8))
            }
            val index=local.getJSONObject("Index")
            send(index,1)
            val reply=read(2)
            val remote=reply.getJSONObject("Index")
            val rows=JSONObject()
            for(k in index.namesList())if(!k.startsWith("desktopDay/")&&index.getLong(k)>remote.optLong(k))
                rows.put(k,local.getJSONObject("Rows").getJSONObject(k))
            send(obj("Index" to index,"Rows" to rows),3)
            reply.put("Sent",read(4).getInt("Accepted"))
            return reply
        }
    }
}


