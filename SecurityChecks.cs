using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace TitanToolsDesktopSync {
    internal static class SecurityChecks {
        private sealed class Endpoint : HttpMessageHandler {
            private readonly string key;
            private readonly bool loot;
            private readonly bool permitted;
            internal int Posts;
            internal Endpoint(string key,bool loot=false,bool permitted=true) { this.key=key;this.loot=loot;this.permitted=permitted; }
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellation) {
                Assert(request.RequestUri.AbsoluteUri=="https://forever.titan-guild.com.au/api/profession-sync"+(loot?"/loot-history":""),"Unexpected destination");
                Assert(request.Headers.Authorization.Parameter==key && !request.Headers.Contains("Cookie"),"Unexpected credentials");
                if(loot && request.Method==HttpMethod.Get) {
                    Assert(request.Content==null,"Permissions check must not transmit any loot data");
                    return Task.FromResult(new HttpResponseMessage(permitted?HttpStatusCode.NoContent:HttpStatusCode.Forbidden));
                }
                Assert(request.Method==HttpMethod.Post,"Unexpected upload method");
                Posts++;
                string body=request.Content.ReadAsStringAsync().GetAwaiter().GetResult();
                Assert(body==(loot?"{\"text\":\"loot envelope\"}":"{\"text\":\"recipe envelope\",\"snapshotAt\":123}") && !body.Contains(key),"Unexpected payload");
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) {
                    Content=new StringContent(loot?"{\"added\":1,\"duplicates\":0}":"{\"saved\":1,\"held\":0,\"unchanged\":0,\"skipped\":[]}",Encoding.UTF8,"application/json")
                });
            }
        }
        internal static void Assert(bool condition,string message) { if(!condition) throw new InvalidOperationException(message); }
        private static int Main(string[] args) {
            string key="titan_recipe_"+new String('A',43);
            string encrypted=RecipeSync.Protect(key);
            Assert(!encrypted.Contains(key) && RecipeSync.Unprotect(encrypted)==key,"Windows user encryption did not round-trip");
            Assert(RecipeSync.Send("recipe envelope",123,key,new Endpoint(key)).saved==1,"Expected bounded Tracker JSON report");
            Assert(RecipeSync.SendLoot("loot envelope",key,new Endpoint(key,true)).added==1,"Expected loot-only HTTP report");
            var denied=new Endpoint(key,true,false);
            try { RecipeSync.SendLoot("loot envelope",key,denied); throw new Exception("Device permission was ignored."); }
            catch(InvalidDataException) { Assert(denied.Posts==0,"Loot data was sent despite denied permission"); }
            string tmp=Path.Combine(Path.GetTempPath(),"TitanDesktopFixture-"+Guid.NewGuid().ToString("N"),"SavedVariables");
            Directory.CreateDirectory(tmp);
            string file=Path.Combine(tmp,"TitanTools.lua");
            try {
                string sample="TitanToolsProfessionCache = { [\"version\"]=1, [\"owners\"]={[\"Player-1\"]={[\"name\"]=\"Sample Smith\",[\"professions\"]={[165]={[\"revision\"]=100,[\"digest\"]=\""+Digest("2149")+"\","+
                    "[\"ids\"]={2149}},[356]={[\"revision\"]=100,[\"digest\"]=\""+Digest("33095")+"\",[\"ids\"]={33095}}}}} }\nTitanToolsData={ [\"unrelated\"]=\"Private\" }";
                File.WriteAllText(file,sample,new UTF8Encoding(false));
                var cache=new RecipeCache(file,false);
                Assert(cache.ExportLoot()==null,"A recipe-only cache must never fabricate loot awards");
                int count;
                var envelope=cache.Export("Player-1",out count);
                string payload=Encoding.UTF8.GetString(Convert.FromBase64String(envelope.Split('.')[4]));
                Assert(cache.Characters().Length==1 && count==1 && payload=="TitanTools\tGuildRecipes\t1\nSample Smith\t165\t2149","Only supported recipe lists should be exported");
                File.WriteAllText(file,sample.Replace("{2149}","{2150}"));
                try { new RecipeCache(file,false).Export("Player-1",out count); throw new Exception("Tampered saved recipe data was accepted."); }
                catch(InvalidDataException) {}
                File.WriteAllText(file,sample.Replace("[\"version\"]=1","[\"version\"]=unsupported"));
                try { new RecipeCache(file,false).Characters(); throw new Exception("An executable-style nonliteral token was accepted."); }
                catch(InvalidDataException) {}
                const string award="{[\"id\"]=\"fixture-1\",[\"item\"]=\"item:2302:0\",[\"winner\"]=\"Fixture-Titan\",[\"winnerClass\"]=\"DRUID\",[\"winnerLabel\"]=\"Étoile Titan\",[\"reason\"]=\"BIS\",[\"tradedAt\"]=1795736000,[\"started\"]=1795735000,[\"host\"]=\"Host-Titan\",[\"awardedAt\"]=1795735500,[\"awardRevision\"]=0}";
                const string legacy="{[\"item\"]=\"item:2318\",[\"winner\"]=\"Legacy Crafter\"}";
                string history="TitanToolsData = { [\"pending\"]={{[\"secret\"]=\"private\"}},[\"lootHistory\"]={"+award+","+legacy+","+legacy+"},[\"lootImportedHistory\"]={"+award+","+legacy+"},[\"lootDeletedHistory\"]={"+award.Replace("fixture-1","fixture-2")+"}}";
                File.WriteAllText(file,history,new UTF8Encoding(false));
                var data=Convert.FromBase64String(new RecipeCache(file,false).ExportLoot());
                for(int i=0;i<data.Length;i++) data[i]=(byte)((data[i]-37-(i+1)%157)&255);
                const string expected="fixture-1|item:2302:0|Fixture-Titan|DRUID|Étoile Titan|BIS|1795736000|1795735000|Host-Titan||1795735500|0\n|item:2318|Legacy Crafter|||||||||\n|item:2318|Legacy Crafter|||||||||";
                Assert(Encoding.UTF8.GetString(data)=="H|1|"+Digest(expected)+"|"+expected,"Export must match the addon format and contain only valid loot rows");
                File.WriteAllText(file,history.Replace("\"private\"","unsupported()"));
                try { new RecipeCache(file,false).ExportLoot(); throw new Exception("An executable-style loot token was accepted."); }
                catch(InvalidDataException) {}
                if(args.Length==2 && args[0]=="--loot-cache") {
                    string native=new RecipeCache(args[1],false).ExportLoot();
                    if(native==null) Console.WriteLine("Selected save has no eligible loot awards.");
                    else {
                        byte[] bytes=Convert.FromBase64String(native);
                        int lines=1;
                        for(int index=0;index<bytes.Length;index++) if(((bytes[index]-37-(index+1)%157)&255)==10) lines++;
                        Console.WriteLine("Selected save can export "+lines+" loot awards.");
                    }
                } else if(args.Length==2) {
                    string native=new RecipeCache(args[0],false).Export(args[1],out count);
                    using(var sha=System.Security.Cryptography.SHA256.Create()) Console.WriteLine("Native export SHA256 "+BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(native))).Replace("-","").ToLowerInvariant());
                }
                if(args.Length==1 && args[0]=="--scheduler") {
                    string name="TitanTools Verification "+Guid.NewGuid().ToString("N");
                    dynamic service=Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service",true));
                    service.Connect();
                    dynamic root=service.GetFolder("\\");
                    bool registered=false;
                    try {
                        string command=Path.Combine(Environment.SystemDirectory,"where.exe");
                        Scheduler.Register(command,name);
                        registered=true;
                        Assert((string)root.GetTask(name).Definition.Actions.Item(1).Path==command,"Unexpected task action");
                        Assert((string)root.GetTask(name).Definition.Triggers.Item(2).Repetition.Interval=="PT5M","Unexpected task interval");
                        Console.WriteLine("Windows accepted the five-minute native task definition.");
                    } finally {
                        if(registered) root.DeleteTask(name,0);
                    }
                }
                Console.WriteLine("Windows cache bounds and projection, integrity, DPAPI, and upload request tests passed.");
                return 0;
            } finally { if(File.Exists(file)) File.Delete(file);Directory.Delete(tmp);Directory.Delete(Directory.GetParent(tmp).FullName); }
        }
        private static long Digest(string value) {
            long hash=0;
            foreach(byte b in Encoding.UTF8.GetBytes(value)) hash=(hash*131+b)%2147483647;
            return hash;
        }
    }
}
