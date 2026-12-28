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
   // Exactly one character per service. x inherits, - bypasses, a digit selects a strategy.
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
   public static readonly string[] HttpNames={"Разделение Host","Разделение по имени","Разделение в начале","Без обработки"};
   public static readonly string[] UdpNames={"Стандартный","Один повтор","Пять повторов"};
   public static readonly string[] Names={"MultiDisorder","MultiSplit","Split SNI","Disorder SNI","Split 2","Split Host","Disorder 2","Split SLD"};
   public static readonly string[] Tips={
     "Разделение и обратный порядок. Начни с этого варианта.",
     "Разделение по имени сайта без перестановки.",
     "Несколько частей вокруг имени сайта в TLS.",
     "Смена порядка частей на границе имени.",
     "Простое разделение в начале запроса.",
     "Разделение после первой буквы домена.",
     "Две части в обратном порядке.",
     "Разделение по границам домена второго уровня."};
   public static readonly Service[] Items={
     new Service("YouTube","Видео","googlevideo.com"),
     new Service("YouTube","Сайт и приложение","youtube.com,youtu.be,youtube-nocookie.com,youtubei.googleapis.com,youtube.googleapis.com"),
     new Service("YouTube","Превью роликов","ytimg.com,ggpht.com"),
     new Service("Discord","Сайт и приложение","discord.com,discord.gg,discordapp.com"),
     new Service("Discord","Картинки и файлы","discordapp.net,discordcdn.com"),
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

