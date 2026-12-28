using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Serialization;

namespace Z3 {
 public enum Phase { Off, Starting, Running, Stopping, Error }

 [DataContract] public sealed class Preset {
   [DataMember] public string Name;
   [DataMember] public bool All;
   [DataMember] public bool Quic;
   [DataMember] public int Strategy;
   // Exactly one character per service. x inherits, - bypasses, Catalog.Encode selects.
   [DataMember] public string Map;
   [DataMember] public string Extra;
   [DataMember] public string Exclude;
   // Optional fields default to the 3.0 behavior for saved libraries and JSON exports.
   [DataMember(EmitDefaultValue=false)] public string Apps;
   [DataMember(EmitDefaultValue=false)] public bool OnlyApps;
   [DataMember(EmitDefaultValue=false)] public string Rules;
   [DataMember(EmitDefaultValue=false)] public int Http;
   [DataMember(EmitDefaultValue=false)] public int Udp;
   [DataMember(EmitDefaultValue=false)] public int Limit;
   // Optional. Voice is scoped to an approved list of applications and protocol payloads.
   [DataMember(EmitDefaultValue=false)] public int Voice;
   [DataMember(EmitDefaultValue=false)] public string VoiceApps;
   // Non-empty means native per-host adaptive HTTPS. Only integer catalog indices cross IPC.
   [DataMember(EmitDefaultValue=false)] public string Orchestra;
   [DataMember(EmitDefaultValue=false)] public int Threshold;
   public Preset Copy(){return (Preset)MemberwiseClone();}
   public Preset(string name, bool all, bool quic, int strategy){
     Name=name; All=all; Quic=quic; Strategy=strategy; Extra=Exclude="";
     Map=new string('x',Catalog.Items.Length);
   }
   public void Set(int i,char value){ Map=Map.Substring(0,i)+value+Map.Substring(i+1); }
   public int Count { get {return Map.Count(c=>c!='-');} }
 }
 public sealed class Service {
   public readonly string Group,Title,Hosts;
   public Service(string group,string title,string hosts){Group=group;Title=title;Hosts=hosts;}
 }
 public static class Catalog {
   // Stored indices 0..7 are stable, later entries append without shifting old strategies.
   public static char Encode(int i){
      if(i<0||i>=Names.Length)throw new ArgumentOutOfRangeException("i");
      return i<8?(char)('0'+i):(char)(0x100+i);
   }
   public static int Decode(char c){
      if(c>='0'&&c<='7')return c-'0';
      int i=c-0x100;return i>=8&&i<Names.Length?i:-1;
   }
   // Bind display text and the fixed engine setting in one row. The UI only
   // stores indices, and changing a display string cannot affect the command.
   private sealed class Strategy {
     internal readonly string Name, Setting, Tip;
     internal Strategy(string name,string setting,string tip=null){
       Name=name; Setting=setting; Tip=tip;
     }
   }

   private static readonly Strategy[] Tls={
     new Strategy("MultiDisorder","multidisorder:pos=1,midsld",
       "Разделение и обратный порядок. Начни с этого варианта."),
     new Strategy("MultiSplit","multisplit:pos=midsld",
       "Разделение по имени сайта без перестановки."),
     new Strategy("Split SNI","multisplit:pos=2,sniext+1,host+1,endhost-1",
       "Несколько частей вокруг имени сайта в TLS."),
     new Strategy("Disorder SNI","multidisorder:pos=sniext+1,host+1",
       "Смена порядка частей на границе имени."),
     new Strategy("Split 2","multisplit:pos=2",
       "Простое разделение в начале запроса."),
     new Strategy("Split Host","multisplit:pos=host+1",
       "Разделение после первой буквы домена."),
     new Strategy("Disorder 2","multidisorder:pos=2",
       "Две части в обратном порядке."),
     new Strategy("Split SLD","multisplit:pos=sld,endsld",
       "Разделение по границам домена второго уровня."),

     // tcp.txt, MIT mirror 9a62930, (c) 2025-2026 censorliber.
     // Source titles and authors are retained here, including the original
     // title of multisplit_1_midsld whose actual setting has no seqovl.
     new Strategy("MultiSplit split pos 1","multisplit:pos=1", // hz
       "Отдельно отправляется первый байт запроса."),
     new Strategy("MultiSplit seqovl 1 и midsld","multisplit:pos=1,midsld", // hz
       "Первый байт и середина домена. Без перекрытия."),
     new Strategy("MultiDisorder pos=1","multidisorder:pos=1", // community
       "Первый байт запроса отправляется последним."),
     new Strategy("Split Position","multidisorder:pos=100,midsld,sniext+1,endhost-2,-10", // hz
       "Обратный порядок на пяти границах, включая конец запроса."),
     new Strategy("multidisorder_legacy midsld","multidisorder_legacy:pos=1,midsld", // bol-van
       "Первый байт и середина домена. Перестановка внутри пакетов."),
     new Strategy("MultiDisorder legacy pos=6,midsld+2","multidisorder_legacy:pos=6,midsld+2", // community
       "Внутри пакетов, со сдвигом на два байта от середины домена."),

     // Adaptations of tcp.txt. Only the split positions are taken from the
     // named rows. No external patterns, additional actions or flag changes.
     // Мультисплит и смещение +1 / Мультисплит и смещение -1 (hz)
     new Strategy("Split SLD +1","multisplit:pos=sld+1",
       "После первой буквы домена второго уровня."),
     new Strategy("Split SLD −1","multisplit:pos=sld-1",
       "Перед точкой, отделяющей поддомен."),
     // MultiSplit seqovl midsld / MultiSplit и seqovl (hz)
     new Strategy("Split MidSLD −1","multisplit:pos=midsld-1",
       "На байт раньше середины домена второго уровня."),
     new Strategy("Split MidSLD +1","multisplit:pos=midsld+1",
       "На байт позже середины домена второго уровня."),
     // Мультисплит и смещение +1 · вариант 2 (hz)
     new Strategy("Split 2 · Host · SLD","multisplit:pos=2,host,sld+1",
       "Начало запроса, начало имени и первая буква основного домена."),
     // MultiSplit sniext+1 midsld-1 (hz), the marker in the data is midsld.
     new Strategy("Split SNI · MidSLD","multisplit:pos=sniext+1,midsld",
       "После первого байта расширения SNI и в середине домена."),
     // Split и seqovl · устаревшая (hz)
     new Strategy("Split SNI Start","multisplit:pos=sniext",
       "В начале данных расширения SNI."),
     // General ALT7 1.8.4 (Flowseal)
     new Strategy("Split 2 · SNI","multisplit:pos=2,sniext+1",
       "После второго байта запроса и первого байта расширения SNI."),
     // MultiSplit pos 4 midsld+2 seqovl 1 / MultiSplit Pattern 7
     new Strategy("Split 4 · MidSLD +2","multisplit:pos=4,midsld+2",
       "После четырёх байтов и правее середины домена."),
     new Strategy("Split 2 · MidSLD −2","multisplit:pos=2,midsld-2",
       "После двух байтов и левее середины домена."),
     // Fake + stun + MultiSplit pos 2,32
     new Strategy("Split 2 · 32","multisplit:pos=2,32",
       "Две фиксированные границы независимо от имени сайта."),
     // MultiSplit Complex
     new Strategy("MultiSplit Complex · pos","multisplit:pos=1,host+2,sld+2,sld+5,sniext+1,sniext+2,endhost-2",
       "Семь границ в начале запроса, в SNI и в имени сайта."),
     // MultiDisorder seqovl midsld
     new Strategy("Disorder MidSLD −1","multidisorder:pos=midsld-1",
       "Обратный порядок с границей перед серединой домена."),
     // MultiDisorder datanoack deepseek (hz)
     new Strategy("Disorder MidSLD","multidisorder:pos=midsld",
       "Обратный порядок с границей в середине домена."),
     // Default v2 · из Cloudflare (builtin)
     new Strategy("Disorder Host","multidisorder:pos=host+1",
       "Перестановка частей после первой буквы имени сайта."),
     // MultiDisorder Complex
     new Strategy("MultiDisorder Complex · pos","multidisorder:pos=1,host+2,sld+2,sld+5,sniext+1,sniext+2,endhost-2",
       "Семь границ вокруг имени сайта, обратный порядок."),
     // multidisorder_legacy sniext+1 midsld (bol-van)
     new Strategy("Disorder SNI · Legacy","multidisorder_legacy:pos=sniext+1,midsld",
       "Перестановка внутри пакетов на границах SNI и домена."),
     // GoogleVideo MultiDisorder MidSLD
     new Strategy("Disorder MidSLD +2","multidisorder:pos=midsld,midsld+2",
       "Два байта в середине домена отправляются отдельно."),

     // 3.2, indices 32..41. Position-only adaptations from tcp.txt, same MIT
     // snapshot as above. Each comment identifies the source row and author.
     new Strategy("Disorder 3","multidisorder:pos=3", // dis10, hz
       "Обратный порядок на границе длины записи TLS."),
     new Strategy("Disorder 7 · SLD +1","multidisorder:pos=7,sld+1", // launcher_zapret_2_9_1_v1, Dronatar
       "Семь байтов начала запроса и первая буква основного домена."),
     new Strategy("Split 2 · MidSLD","multisplit:pos=2,midsld", // multisplit_17, hz
       "Два байта начала запроса и середина домена."),
     new Strategy("Disorder SLD +1","multidisorder:pos=sld+1", // fake_multidisorder_seqovl_fake_tls, hz
       "Обратный порядок после первой буквы домена второго уровня."),
     new Strategy("Split 3","multisplit:pos=3", // multisplit_seqovl_pos, hz
       "Разделение после типа и версии записи TLS."),
     new Strategy("Disorder 4","multidisorder:pos=4", // ankddev10, hz
       "Обратный порядок между двумя байтами длины записи TLS."),
     new Strategy("Split 3 · MidSLD −1","multisplit:pos=3,midsld-1", // split2_seqovl_652, hz
       "После трёх байтов начала запроса и перед серединой домена."),
     new Strategy("Split 1 · SLD +1","multisplit:pos=1,sld+1", // googlevideo_fake_multisplit, no author listed
       "Первый байт отдельно, затем граница внутри основного домена."),
     new Strategy("Disorder 2 · Legacy","multidisorder_legacy:pos=2", // flowseal_1103_alt5_game_other, Flowseal
       "Перестановка внутри пакета после первых двух байтов."),
     // multidisorder_super_split_md5sig, hz. Omit the HTTP-only method marker.
     new Strategy("Disorder 5 · MidSLD","multidisorder:pos=5,midsld",
       "Перестановка на границах заголовка TLS и середины домена."),

     // Local variants at TLS record, handshake and SNI boundaries.
     new Strategy("Split TLS Record","multisplit:pos=5",
       "Пять байтов заголовка записи TLS отправляются отдельно."),
     new Strategy("Split ClientHello","multisplit:pos=5,9",
       "Заголовок записи TLS и заголовок ClientHello отдельно."),
     new Strategy("Split Host End","multisplit:pos=endhost-1",
       "Граница перед последней буквой имени сайта."),
     new Strategy("Disorder Host End","multidisorder:pos=endhost-1",
       "Сначала последняя буква имени и продолжение запроса."),
     new Strategy("Split SNI · Host","multisplit:pos=sniext,host,endhost",
       "Отдельные части для данных расширения SNI и имени сайта."),
     new Strategy("Disorder SLD","multidisorder:pos=sld,endsld",
       "Перестановка на обеих границах домена второго уровня.")
   };

   private static readonly Strategy[] Http={
     new Strategy("Разделение Host","multisplit:pos=host+1"),
     new Strategy("Разделение по имени","multisplit:pos=midsld"),
     new Strategy("Разделение в начале","multisplit:pos=2"),
     new Strategy("Без обработки",null),
     // http80.txt, same MIT source. Community, followed by hz.
     new Strategy("Disorder","multidisorder:pos=host+1"),
     new Strategy("Disorder Method","multidisorder:pos=method+2,host+1"),
     new Strategy("Split Multi","multisplit:pos=1,method+2,host+1,sld+1"),
     new Strategy("MultiSplit pos 1,3,5,7","multisplit:pos=1,3,5,7"),
     // 3.2, positions only, http80.txt: fake_multisplit_2_fake_http and multisplit_17 (hz).
     new Strategy("Split SLD +1","multisplit:pos=sld+1"),
     new Strategy("Split 2 · MidSLD","multisplit:pos=2,midsld"),
     // The following six rows are from Custom, one action per setting.
     new Strategy("Split Host · Method","multisplit:pos=host+1,method+2"), // http_split_seqovl_5
     new Strategy("Disorder Multi","multidisorder:pos=1,method+2,host+1,sld+1"), // http_syndata_disorder_multi
     new Strategy("Split Method","multisplit:pos=method+2"), // http_split_disorder_combo
     new Strategy("Disorder Host · SLD","multidisorder:pos=host+1,sld+1"), // http_split_disorder_combo
     new Strategy("Disorder 1 · Host","multidisorder:pos=1,host+1"), // http_mgts_killer_v1
     new Strategy("Split 1 · Host · MidSLD","multisplit:pos=1,host+1,midsld") // http_fake_methodeol_shift_multisplit
   };
   private static readonly Strategy[] Udp={
     new Strategy("Стандартный","fake:blob=fake_default_quic:repeats=3"),
     new Strategy("Один повтор","fake:blob=fake_default_quic:repeats=1"),
     new Strategy("Пять повторов","fake:blob=fake_default_quic:repeats=5"),
     // udp.txt, community: fake_2_n2_test_2 and fake_4_google (repeat counts
     // only), fake_2_n2. Always use the built-in QUIC sample on Initial only.
     new Strategy("Два повтора","fake:blob=fake_default_quic:repeats=2"),
     new Strategy("Четыре повтора","fake:blob=fake_default_quic:repeats=4"),
     new Strategy("Шесть повторов","fake:blob=fake_default_quic:repeats=6")
   };
   // voice.txt, same MIT snapshot: fake_x4_stun_discord, fake_stun_discord_0x00
   // (Dronator), fake_x6_stun_discord (Community). Restrict direction explicitly.
   private static readonly Strategy[] Voice={
     new Strategy("Выключено",null),
     new Strategy("Обычный","fake:blob=0x00:repeats=4:dir=out"),
     new Strategy("Мягкий","fake:blob=0x00:repeats=1:dir=out"),
     new Strategy("Усиленный","fake:blob=0x00:repeats=6:dir=out")
   };
   public static readonly string[] VoiceNames=Voice.Select(s=>s.Name).ToArray();
   public static readonly string[] Names=Tls.Select(s=>s.Name).ToArray();
   public static readonly string[] Tips=Tls.Select(s=>s.Tip).ToArray();
   public static readonly string[] HttpNames=Http.Select(s=>s.Name).ToArray();
   public static readonly string[] UdpNames=Udp.Select(s=>s.Name).ToArray();
   internal static string TlsSetting(int index){return Tls[index].Setting;}
   internal static string HttpSetting(int index){return Http[index].Setting;}
   internal static string UdpSetting(int index){return Udp[index].Setting;}
   internal static string VoiceSetting(int index){return Voice[index].Setting;}
   public static readonly Service[] Items={
     new Service("YouTube","Видео","googlevideo.com"),
     new Service("YouTube","Сайт и приложение","youtube.com,youtu.be,youtube-nocookie.com,youtubei.googleapis.com,youtube.googleapis.com"),
     new Service("YouTube","Превью роликов","ytimg.com,ggpht.com"),
     // Keep the first host stable for TXT imports. Named subdomains make the
     // gateway, updates and CDN endpoints searchable in the existing groups.
     new Service("Discord","Сайт и приложение","discord.com,discord.gg,discordapp.com,gateway.discord.gg,updates.discord.com,cdn.discordapp.com"),
     new Service("Discord","Картинки и файлы","discordapp.net,discordcdn.com,media.discordapp.net,images-ext-1.discordapp.net,images-ext-2.discordapp.net"),
     new Service("Discord","Медиа по HTTPS","discord.media"),
     new Service("GitHub","Сайт","github.com"),
     new Service("GitHub","Файлы и картинки","githubusercontent.com,githubassets.com"),
     new Service("Мессенджеры","Telegram Web","telegram.org,t.me"),
     new Service("Мессенджеры","WhatsApp Web","whatsapp.com,whatsapp.net"),
     new Service("Мессенджеры","Signal","signal.org"),
     new Service("Соцсети","X / Twitter","twitter.com,x.com,twimg.com"),
     new Service("Соцсети","Instagram","instagram.com,cdninstagram.com"),
     new Service("Соцсети","Facebook","facebook.com,fbcdn.net"),
     new Service("Соцсети","Reddit","reddit.com,redd.it"),
     new Service("Видео","Twitch","twitch.tv,ttvnw.net"),
     new Service("Видео","TikTok","tiktok.com,tiktokcdn.com"),
     new Service("Видео","Vimeo","vimeo.com,vimeocdn.com"),
     new Service("Игры","Steam","steampowered.com,steamcommunity.com,steamstatic.com"),
     new Service("Игры","Epic Games","epicgames.com,unrealengine.com"),
     new Service("Игры","Roblox","roblox.com,rbxcdn.com"),
     new Service("Сервисы","ChatGPT","chatgpt.com,openai.com,oaistatic.com,oaiusercontent.com"),
     new Service("Сервисы","Notion","notion.so,notion.site"),
     new Service("Сервисы","Spotify","spotify.com,scdn.co"),
     new Service("Другие сайты","Видео 18+","pornhub.com,phncdn.com")
   };
 }
}
