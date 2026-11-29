using System;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Reflection;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

[assembly: AssemblyTitle("TitanTools Desktop Sync")]
[assembly: AssemblyProduct("TitanTools Desktop Sync")]
[assembly: AssemblyVersion("1.2.0.0")]
[assembly: AssemblyFileVersion("1.2.0.0")]

namespace TitanToolsDesktopSync {
    internal static class Program {
        [STAThread]
        private static int Main(string[] args) {
            if (args.Length==1 && args[0]=="--background") {
                try { return RecipeSync.Run(); }
                catch { return 1; }
            }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            using (var helmet = Icon.ExtractAssociatedIcon(Application.ExecutablePath))
            using (var window = new Setup()) {
                if (helmet != null) window.Icon = helmet;
                Application.Run(window);
            }
            return 0;
        }
    }

    internal sealed class Settings {
        public Settings() { includeGuildCache=true; }
        public string source {get;set;}
        public string owner {get;set;}
        public string profileId {get;set;}
        public string protectedKey {get;set;}
        public bool includeGuildCache {get;set;}
    }
    internal sealed class Report {
        public long snapshotAt {get;set;}
        public string fingerprint {get;set;}
        public string profileId {get;set;}
        public string lastSuccess {get;set;}
        public string error {get;set;}
        public SyncResult result {get;set;}
        public LootReport loot {get;set;}
    }
    internal sealed class LootReport {
        public string fingerprint {get;set;}
        public string error {get;set;}
        public string lastSuccess {get;set;}
        public LootResult result {get;set;}
    }
    internal sealed class LootResult {
        public int added {get;set;}
        public int duplicates {get;set;}
    }
    internal sealed class SyncResult {
        public int saved {get;set;}
        public int held {get;set;}
        public int unchanged {get;set;}
        public Skip[] skipped {get;set;}
        public string error {get;set;}
    }
    internal sealed class Skip {
        public string character {get;set;}
        public int profession {get;set;}
        public string reason {get;set;}
    }

    internal static class RecipeSync {
        internal const string Website="https://forever.titan-guild.com.au/";
        internal static readonly string Folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"TitanToolsRecipeSync");
        internal static readonly string Executable=Path.Combine(Folder,"TitanToolsDesktopSync.exe");
        internal static readonly string TaskName="TitanTools Profession Sync ("+WindowsIdentity.GetCurrent().User.Value+")";
        private static readonly string SettingsFile=Path.Combine(Folder,"settings.json"), ReportFile=Path.Combine(Folder,"last-sync.json");
        private static readonly Regex KeyPattern=new Regex(@"\Atitan_recipe_[A-Za-z0-9_-]{43}\z",RegexOptions.CultureInvariant);
        private static JavaScriptSerializer Json() { return new JavaScriptSerializer {MaxJsonLength=1024*1024,RecursionLimit=16}; }

        internal static Settings ReadSettings() { return Read<Settings>(SettingsFile); }
        internal static Report ReadReport() { return Read<Report>(ReportFile); }
        internal static bool ValidKey(string key) { return key!=null && KeyPattern.IsMatch(key); }
        private static T Read<T>(string path) where T:class {
            var file=new FileInfo(path);
            if (!file.Exists) return null;
            if(file.Length>1024*1024) throw new InvalidDataException("A local sync file exceeds the size limit.");
            return Json().Deserialize<T>(File.ReadAllText(path,Encoding.UTF8));
        }
        private static void Save(string path, object data) {
            string temp=path+"."+Guid.NewGuid().ToString("N");
            try {
                File.WriteAllText(temp,Json().Serialize(data),new UTF8Encoding(false));
                if(File.Exists(path)) File.Replace(temp,path,null);
                else File.Move(temp,path);
            } finally { if(File.Exists(temp)) File.Delete(temp); }
        }

        internal static string Protect(string key) {
            if(!ValidKey(key)) throw new InvalidDataException("Enter the device key from Profession Hub.");
            byte[] bytes=Encoding.Unicode.GetBytes(key);
            try { return "dpapi:"+Convert.ToBase64String(ProtectedData.Protect(bytes,null,DataProtectionScope.CurrentUser)); }
            finally { Array.Clear(bytes,0,bytes.Length); }
        }
        internal static string Unprotect(string value) {
            if(String.IsNullOrEmpty(value) || value.Length>8192) throw new InvalidDataException("The stored device key is missing or invalid.");
            byte[] cipher;
            if(value.StartsWith("dpapi:",StringComparison.Ordinal)) cipher=Convert.FromBase64String(value.Substring(6));
            else if(Regex.IsMatch(value,@"\A(?:[A-Fa-f0-9]{2})+\z")) {
                cipher=new byte[value.Length/2];
                for(int index=0;index<cipher.Length;index++) cipher[index]=Convert.ToByte(value.Substring(index*2,2),16);
            } else throw new InvalidDataException("The stored device key is invalid.");
            byte[] bytes=ProtectedData.Unprotect(cipher,null,DataProtectionScope.CurrentUser);
            try { return Encoding.Unicode.GetString(bytes); }
            finally { Array.Clear(bytes,0,bytes.Length); }
        }
        private static string Fingerprint(string text) {
            using(var sha=SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(text))).Replace("-","").ToLowerInvariant();
        }
        internal static int Run() { return WithLock(Upload); }
        private static int WithLock(Func<int> action) {
            using(var gate=new Mutex(false,@"Local\"+TaskName)) {
                bool owned;
                try { owned=gate.WaitOne(0); } catch(AbandonedMutexException) { owned=true; }
                if(!owned) return 0;
                try { return action(); }
                finally { gate.ReleaseMutex(); }
            }
        }
        private static int Upload() {
            var settings=ReadSettings();
            if(settings==null) return 0;
            var previous=ReadReport() ?? new Report();
            if(previous.profileId!=settings.profileId) previous=new Report {profileId=settings.profileId};
            string lastReport=Json().Serialize(previous);
            RecipeCache cache=null;
            string sourceError=TrySync(delegate { cache=new RecipeCache(settings.source,true); });
            if(sourceError!=null) {
                previous.error=sourceError;
                if(Json().Serialize(previous)!=lastReport) Save(ReportFile,previous);
                return 1;
            }
            string token=null;
            Func<string> key=()=>token ?? (token=Unprotect(settings.protectedKey));
            previous.error=TrySync(delegate {
                string owner=settings.owner;
                if(String.IsNullOrEmpty(owner)) {
                    var profiles=cache.Characters();
                    if(profiles.Length!=1) return;
                    owner=profiles[0].Id;
                }
                int count;
                string text=cache.Export(owner,out count,settings.includeGuildCache);
                string hash=Fingerprint(text);
                if(previous.error==null && previous.fingerprint==hash) {
                    if(previous.snapshotAt==cache.SnapshotAt) return;
                    if(previous.result!=null && previous.result.held==0 && previous.result.skipped.Length==0) {
                        previous.snapshotAt=cache.SnapshotAt;
                        return;
                    }
                }
                previous.result=Send(text,cache.SnapshotAt,key());
                previous.snapshotAt=cache.SnapshotAt;
                previous.fingerprint=hash;
                previous.lastSuccess=ReportTime();
            });
            var loot=previous.loot ?? (previous.loot=new LootReport());
            loot.error=TrySync(delegate {
                string text=cache.ExportLoot();
                if(text==null) return;
                string hash=Fingerprint(text);
                if(loot.error==null && loot.fingerprint==hash) return;
                loot.result=SendLoot(text,key());
                loot.fingerprint=hash;
                loot.lastSuccess=ReportTime();
            });
            if(Json().Serialize(previous)!=lastReport) Save(ReportFile,previous);
            return previous.error!=null || loot.error!=null ? 1 : 0;
        }
        private static string ReportTime() { return DateTimeOffset.UtcNow.ToString("o",CultureInfo.InvariantCulture); }
        private static string TrySync(Action action) {
            try { action(); return null; }
            catch(UnauthorizedAccessException) { return "Windows could not read the selected file. Check its location and access."; }
            catch(CryptographicException) { return "Windows cannot read this device key. Pair the app again under this Windows account."; }
            catch(HttpRequestException) { return "The Tracker could not be reached. The next check will retry."; }
            catch(TaskCanceledException) { return "The Tracker took too long to reply. The next check will retry."; }
            catch(InvalidDataException error) { return error.Message; }
            catch(DecoderFallbackException) { return "The TitanTools save contains invalid text."; }
            catch(IOException error) { return error.Message; }
        }
        private const string RecipeRoute="api/profession-sync", LootRoute=RecipeRoute+"/loot-history";
        internal static SyncResult Send(string text,long time,string key,HttpMessageHandler handler=null) {
            using(var client=Connect(key,handler)) {
                var answer=Send<SyncResult>(client,RecipeRoute,new {text=text,snapshotAt=time},key);
                if(answer==null || answer.skipped==null || answer.saved<0 || answer.held<0 || answer.unchanged<0)
                    throw new InvalidDataException("The Tracker returned an invalid recipe sync report.");
                return answer;
            }
        }
        internal static LootResult SendLoot(string text,string key,HttpMessageHandler handler=null) {
            using(var client=Connect(key,handler)) {
                CheckDeviceAccess(client,key);
                var answer=Send<LootResult>(client,LootRoute,new {text=text},key);
                if(answer==null || answer.added<0 || answer.added>500 || answer.duplicates<0 || answer.duplicates>500
                    || answer.added+answer.duplicates<1 || answer.added+answer.duplicates>500)
                    throw new InvalidDataException("The Tracker returned an invalid loot sync report.");
                return answer;
            }
        }
        private static void CheckDeviceAccess(HttpClient client,string key) {
            using(var request=NewRequest(HttpMethod.Get,LootRoute,key))
            using(var reply=client.SendAsync(request).GetAwaiter().GetResult()) {
                CheckStatus(reply,true);
                if(reply.StatusCode!=HttpStatusCode.NoContent)
                    throw new InvalidDataException("The Tracker could not verify this device key.");
            }
        }
        private static string CheckAndProtectKey(string key) {
            string protectedKey=Protect(key);
            string error=TrySync(delegate { using(var client=Connect(key,null)) CheckDeviceAccess(client,key); });
            if(error!=null) throw new InvalidDataException(error);
            return protectedKey;
        }
        private static HttpClient Connect(string key,HttpMessageHandler handler) {
            if(!ValidKey(key)) throw new InvalidDataException("The device key is invalid. Pair the app again.");
            if(handler==null) {
                ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
                handler=new HttpClientHandler {AllowAutoRedirect=false,UseCookies=false,UseDefaultCredentials=false};
            }
            return new HttpClient(handler) {Timeout=TimeSpan.FromSeconds(20),MaxResponseContentBufferSize=1024*1024};
        }
        private static HttpRequestMessage NewRequest(HttpMethod method,string route,string key) {
            var request=new HttpRequestMessage(method,Website+route);
            request.Headers.Authorization=new AuthenticationHeaderValue("Bearer",key);
            return request;
        }
        private static T Send<T>(HttpClient client,string route,object body,string key) {
            using(var request=NewRequest(HttpMethod.Post,route,key)) {
                request.Content=new StringContent(Json().Serialize(body),Encoding.UTF8,"application/json");
                using(var reply=client.SendAsync(request).GetAwaiter().GetResult()) {
                    CheckStatus(reply,route==LootRoute);
                    try { return Json().Deserialize<T>(reply.Content.ReadAsStringAsync().GetAwaiter().GetResult()); }
                    catch(ArgumentException) { throw new InvalidDataException("The Tracker returned an invalid sync report."); }
                    catch(InvalidOperationException) { throw new InvalidDataException("The Tracker returned an invalid sync report."); }
                }
            }
        }
        private static void CheckStatus(HttpResponseMessage reply,bool loot) {
            if(reply.IsSuccessStatusCode) return;
            string error;
            switch((int)reply.StatusCode) {
                case 401:error="This device key has been revoked or is no longer valid.";break;
                case 403:error="Current guild access and an approved character link are required to sync "+(loot?"loot history.":"recipes.");break;
                case 404:case 405:error=loot ? "The Tracker has not enabled loot history uploads yet." : "Tracker sync returned HTTP "+(int)reply.StatusCode+".";break;
                case 409:error="Wait for WoW to write a newer save, then try again.";break;
                case 429:case 503:error="The Tracker is busy. The next scheduled check will retry.";break;
                default:error="Tracker sync returned HTTP "+(int)reply.StatusCode+".";break;
            }
            throw new InvalidDataException(error);
        }

        internal static void Pair(string source,string owner,string key,bool includeGuildCache) {
            string protectedKey=CheckAndProtectKey(key);
            ChangeInstallation(delegate {
                Directory.CreateDirectory(Folder);
                CopyApp();
                Scheduler.Register(Executable,TaskName,false);
                Save(SettingsFile,new Settings {
                    source=source,owner=owner,protectedKey=protectedKey,
                    profileId=Guid.NewGuid().ToString("N"),includeGuildCache=includeGuildCache
                });
            });
        }
        private static Settings RequirePairing() {
            var settings=ReadSettings();
            if(settings==null || String.IsNullOrEmpty(settings.protectedKey))
                throw new InvalidOperationException("Pair this PC first.");
            return settings;
        }
        internal static void SaveAccount(string source,string owner,bool includeGuildCache) {
            ChangeInstallation(delegate {
                var settings=RequirePairing();
                settings.source=source;
                settings.owner=owner;
                settings.includeGuildCache=includeGuildCache;
                settings.profileId=Guid.NewGuid().ToString("N");
                Save(SettingsFile,settings);
            });
        }
        internal static void ReplaceKey(string key) {
            string protectedKey=CheckAndProtectKey(key);
            ChangeInstallation(delegate {
                var settings=RequirePairing();
                settings.protectedKey=protectedKey;
                settings.profileId=Guid.NewGuid().ToString("N");
                Save(SettingsFile,settings);
            });
        }
        private static void CopyApp() {
            string running=Application.ExecutablePath;
            if(String.Equals(running,Executable,StringComparison.OrdinalIgnoreCase)) return;
            string temp=Executable+"."+Guid.NewGuid().ToString("N");
            try {
                File.Copy(running,temp);
                if(File.Exists(Executable)) File.Replace(temp,Executable,null);
                else File.Move(temp,Executable);
            } finally { if(File.Exists(temp)) File.Delete(temp); }
        }
        internal static void UpdateInstalledApp() {
            if(String.Equals(Application.ExecutablePath,Executable,StringComparison.OrdinalIgnoreCase)) return;
            ChangeInstallation(delegate {
                RequirePairing();
                if(File.Exists(Executable) && AssemblyName.GetAssemblyName(Executable).Version>=Assembly.GetExecutingAssembly().GetName().Version) return;
                bool? enabled=Scheduler.IsEnabled();
                CopyApp();
                if(enabled.HasValue && !Scheduler.UsesInstalledApp()) Scheduler.Register(Executable,TaskName,enabled.Value);
            });
        }
        internal static void SetBackgroundSync(bool enabled) {
            RequirePairing();
            if(Scheduler.UsesInstalledApp()) {
                Scheduler.Toggle(enabled);
                return;
            }
            if(!enabled && Scheduler.IsEnabled().HasValue) {
                Scheduler.Toggle(false);
                return;
            }
            if(!enabled) return;
            ChangeInstallation(delegate {
                if(!File.Exists(Executable)) CopyApp();
                Scheduler.Register(Executable,TaskName,true);
            });
        }
        private static void ChangeInstallation(Action action) {
            bool ran=false;
            WithLock(delegate {
                action();
                ran=true;
                return 0;
            });
            if(!ran) throw new InvalidOperationException("A sync is already running. Try again in a few seconds.");
        }
    }

    internal static class Scheduler {
        private static dynamic Root() {
            dynamic service=Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service",true));
            service.Connect();
            return service.GetFolder("\\");
        }
        private static dynamic Find() {
            try { return Root().GetTask(RecipeSync.TaskName); }
            catch(System.Runtime.InteropServices.COMException error) {
                if(error.ErrorCode==unchecked((int)0x80070002)) return null;
                throw;
            }
        }
        internal static bool? IsEnabled() {
            dynamic task=Find();
            return task==null ? (bool?)null : (bool)task.Enabled;
        }
        internal static bool UsesInstalledApp() {
            dynamic task=Find();
            if(task==null) return false;
            dynamic actions=task.Definition.Actions;
            if((int)actions.Count!=1) return false;
            dynamic action=actions.Item(1);
            return (int)action.Type==0 && String.Equals((string)action.Path,RecipeSync.Executable,StringComparison.OrdinalIgnoreCase)
                && (string)action.Arguments=="--background";
        }
        internal static void Toggle(bool enabled) {
            dynamic task=Find();
            if(task==null) throw new InvalidOperationException("Set up this PC first.");
            task.Enabled=enabled;
        }
        internal static void Register(string executable,string taskName,bool enabled=true) {
            dynamic service=Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service",true));
            service.Connect();
            dynamic definition=service.NewTask(0);
            string user=WindowsIdentity.GetCurrent().Name;
            definition.RegistrationInfo.Description="Sync saved TitanTools recipes and authorised loot history with the Titan Guild Tracker.";
            definition.Principal.UserId=user;
            definition.Principal.LogonType=3;
            definition.Principal.RunLevel=0;
            definition.Settings.StartWhenAvailable=true;
            definition.Settings.Enabled=enabled;
            definition.Settings.MultipleInstances=2;
            definition.Settings.DisallowStartIfOnBatteries=false;
            definition.Settings.StopIfGoingOnBatteries=false;
            definition.Settings.ExecutionTimeLimit="PT2M";
            dynamic logon=definition.Triggers.Create(9);
            logon.UserId=user;
            dynamic repeat=definition.Triggers.Create(1);
            repeat.StartBoundary=DateTime.Now.AddMinutes(1).ToString("yyyy-MM-dd'T'HH:mm:ss",CultureInfo.InvariantCulture);
            repeat.Repetition.Interval="PT5M";
            dynamic action=definition.Actions.Create(0);
            action.Path=executable;
            action.Arguments="--background";
            action.WorkingDirectory=RecipeSync.Folder;
            service.GetFolder("\\").RegisterTaskDefinition(taskName,definition,6,user,null,3,null);
        }
    }

}
