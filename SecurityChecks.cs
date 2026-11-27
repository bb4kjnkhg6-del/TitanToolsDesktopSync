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
            internal Endpoint(string key) { this.key=key; }
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellation) {
                Assert(request.RequestUri.AbsoluteUri=="https://forever.titan-guild.com.au/api/profession-sync","Unexpected destination");
                Assert(request.Method==HttpMethod.Post && request.Headers.Authorization.Parameter==key && !request.Headers.Contains("Cookie"),"Unexpected credentials");
                string body=request.Content.ReadAsStringAsync().GetAwaiter().GetResult();
                Assert(body.Contains("snapshotAt") && body.Contains("recipe envelope") && !body.Contains(key),"Unexpected payload");
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) {
                    Content=new StringContent("{\"saved\":1,\"held\":0,\"unchanged\":0,\"skipped\":[]}",Encoding.UTF8,"application/json")
                });
            }
        }
        internal static void Assert(bool condition,string message) { if(!condition) throw new InvalidOperationException(message); }
        private static int Main(string[] args) {
            string key="titan_recipe_"+new String('A',43);
            string encrypted=RecipeSync.Protect(key);
            Assert(!encrypted.Contains(key) && RecipeSync.Unprotect(encrypted)==key,"Windows user encryption did not round-trip");
            Assert(RecipeSync.Send("recipe envelope",123,key,new Endpoint(key)).saved==1,"Expected bounded Tracker JSON report");
            string tmp=Path.Combine(Path.GetTempPath(),"TitanDesktopFixture-"+Guid.NewGuid().ToString("N"),"SavedVariables");
            Directory.CreateDirectory(tmp);
            string file=Path.Combine(tmp,"TitanTools.lua");
            try {
                string sample="TitanToolsProfessionCache = { [\"version\"]=1, [\"owners\"]={[\"Player-1\"]={[\"name\"]=\"Sample Smith\",[\"professions\"]={[165]={[\"revision\"]=100,[\"digest\"]=\""+Digest("2149")+"\","+
                    "[\"ids\"]={2149}},[356]={[\"revision\"]=100,[\"digest\"]=\""+Digest("33095")+"\",[\"ids\"]={33095}}}}} }\nTitanToolsData={ [\"unrelated\"]=\"Private\" }";
                File.WriteAllText(file,sample,new UTF8Encoding(false));
                var cache=new RecipeCache(file,false);
                int count;
                var envelope=cache.Export("Player-1",out count);
                string payload=Encoding.UTF8.GetString(Convert.FromBase64String(envelope.Split('.')[4]));
                Assert(cache.Characters().Length==1 && count==1 && payload=="TitanTools\tGuildRecipes\t1\nSample Smith\t165\t2149","Only supported recipe lists should be exported");
                File.WriteAllText(file,sample.Replace("{2149}","{2150}"));
                try { new RecipeCache(file,false).Export("Player-1",out count); throw new Exception("Tampered saved recipe data was accepted."); }
                catch(InvalidDataException) {}
                File.WriteAllText(file,sample.Replace("[\"version\"]=1","[\"version\"]=unsupported"));
                try { new RecipeCache(file,false); throw new Exception("An executable-style nonliteral token was accepted."); }
                catch(InvalidDataException) {}
                if(args.Length==2) {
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
