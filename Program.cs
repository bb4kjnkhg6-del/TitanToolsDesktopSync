using System;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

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
            try {
                var cache=new RecipeCache(settings.source,true);
                int count;
                string text=cache.Export(settings.owner,out count,settings.includeGuildCache);
                string hash=Fingerprint(text);
                if(previous.error==null && previous.fingerprint==hash) {
                    if(previous.snapshotAt==cache.SnapshotAt) return 0;
                    if(previous.result!=null && previous.result.held==0 && previous.result.skipped.Length==0) {
                        previous.snapshotAt=cache.SnapshotAt; Save(ReportFile,previous); return 0;
                    }
                }
                var answer=Send(text,cache.SnapshotAt,Unprotect(settings.protectedKey));
                Save(ReportFile,new Report {snapshotAt=cache.SnapshotAt,fingerprint=hash,profileId=settings.profileId,
                    result=answer,lastSuccess=DateTimeOffset.UtcNow.ToString("o",CultureInfo.InvariantCulture)});
                return 0;
            } catch(UnauthorizedAccessException) { previous.error="Windows could not read the selected file. Check its location and access."; }
              catch(CryptographicException) { previous.error="Windows cannot read this device key. Pair the app again under this Windows account."; }
              catch(HttpRequestException) { previous.error="The Tracker could not be reached. The next check will retry."; }
              catch(TaskCanceledException) { previous.error="The Tracker took too long to reply. The next check will retry."; }
              catch(InvalidDataException error) { previous.error=error.Message; }
              catch(IOException error) { previous.error=error.Message; }
            Save(ReportFile,previous);
            return 1;
        }
        internal static SyncResult Send(string text,long time,string key,HttpMessageHandler handler=null) {
            if(!ValidKey(key)) throw new InvalidDataException("The device key is invalid. Pair the app again.");
            if(handler==null) {
                ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
                handler=new HttpClientHandler {AllowAutoRedirect=false,UseCookies=false,UseDefaultCredentials=false};
            }
            using(var client=new HttpClient(handler) {Timeout=TimeSpan.FromSeconds(20),MaxResponseContentBufferSize=1024*1024})
            using(var request=new HttpRequestMessage(HttpMethod.Post,Website+"api/profession-sync")) {
                request.Headers.Authorization=new AuthenticationHeaderValue("Bearer",key);
                request.Content=new StringContent(Json().Serialize(new {text=text,snapshotAt=time}),Encoding.UTF8,"application/json");
                using(var reply=client.SendAsync(request).GetAwaiter().GetResult()) {
                    if(!reply.IsSuccessStatusCode) {
                        string error;
                        switch((int)reply.StatusCode) {
                            case 401:error="This device key has been revoked or is no longer valid.";break;
                            case 403:error="Your current guild access is required to sync recipes.";break;
                            case 409:error="Wait for WoW to write a newer save, then try again.";break;
                            case 429:case 503:error="The Tracker is busy. The next scheduled check will retry.";break;
                            default:error="Tracker sync returned HTTP "+(int)reply.StatusCode+".";break;
                        }
                        throw new InvalidDataException(error);
                    }
                    var answer=Json().Deserialize<SyncResult>(reply.Content.ReadAsStringAsync().GetAwaiter().GetResult());
                    if(answer==null || answer.skipped==null || answer.saved<0 || answer.held<0 || answer.unchanged<0)
                        throw new InvalidDataException("The Tracker returned an invalid recipe sync report.");
                    return answer;
                }
            }
        }

        internal static void Pair(string source,string owner,string key,bool includeGuildCache) {
            var settings=new Settings {source=source,owner=owner,protectedKey=Protect(key),profileId=Guid.NewGuid().ToString("N"),includeGuildCache=includeGuildCache};
            Install(settings);
        }
        internal static void Install(Settings settings=null) {
            bool ran=false;
            WithLock(delegate {
                Directory.CreateDirectory(Folder);
                string running=Application.ExecutablePath;
                if(!String.Equals(running,Executable,StringComparison.OrdinalIgnoreCase)) File.Copy(running,Executable,true);
                Scheduler.Register(Executable,TaskName);
                if(settings!=null) Save(SettingsFile,settings);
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
        internal static string Status() {
            dynamic task=Find();
            return task==null ? "Automatic sync is off." : task.Enabled ? "Automatic sync is on. Checks run every five minutes while signed in." : "Automatic sync is paused.";
        }
        internal static void Toggle(bool enabled) {
            dynamic task=Find();
            if(task==null) throw new InvalidOperationException("Set up this PC first.");
            task.Enabled=enabled;
        }
        internal static void Register(string executable,string taskName) {
            dynamic service=Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service",true));
            service.Connect();
            dynamic definition=service.NewTask(0);
            string user=WindowsIdentity.GetCurrent().Name;
            definition.RegistrationInfo.Description="Sync fresh saved WoW recipe lists with the TitanTools Profession Hub.";
            definition.Principal.UserId=user;
            definition.Principal.LogonType=3;
            definition.Principal.RunLevel=0;
            definition.Settings.StartWhenAvailable=true;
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

    internal sealed class Setup : Form {
        private readonly ComboBox source=new ComboBox {DropDownStyle=ComboBoxStyle.DropDownList,Dock=DockStyle.Fill};
        private readonly ComboBox character=new ComboBox {DropDownStyle=ComboBoxStyle.DropDownList,Dock=DockStyle.Fill};
        private readonly TextBox key=new TextBox {UseSystemPasswordChar=true,Dock=DockStyle.Fill,MaxLength=100,ShortcutsEnabled=true};
        private readonly Label keyHint=new Label {Text="Enter an approved device key to pair this PC.",AutoSize=true};
        private readonly TextBox report=new TextBox {Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Vertical,Dock=DockStyle.Fill,TabStop=false};
        private readonly Label status=new Label {AutoSize=true,Dock=DockStyle.Fill,Padding=new Padding(0,6,0,6)};
        private readonly Button pair=new Button {Text="Pair and enable",AutoSize=true};
        private readonly Button sync=new Button {Text="Sync now",AutoSize=true};
        private readonly Button toggle=new Button {Text="Pause / resume",AutoSize=true};
        private readonly Button upgrade=new Button {Text="Install quiet background sync",AutoSize=true};
        private readonly CheckBox collector=new CheckBox {Text="Include guild reports (collector keys)",AutoSize=true};

        internal Setup() {
            Text="TitanTools Desktop Sync";
            Font=SystemFonts.MessageBoxFont;
            StartPosition=FormStartPosition.CenterScreen;
            ClientSize=new Size(620,475);
            MinimumSize=new Size(480,430);
            var layout=new TableLayoutPanel {ColumnCount=2,RowCount=11,AutoScroll=true,Dock=DockStyle.Fill,Padding=new Padding(18)};
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            for(int row=0;row<10;row++) layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            var heading=new Label {Text="Keep the guild recipe directory up to date",Font=new Font(Font,FontStyle.Bold),AutoSize=true,Padding=new Padding(0,0,0,10)};
            layout.Controls.Add(heading,0,0);layout.SetColumnSpan(heading,2);
            var browse=new Button {Text="Browse…",AutoSize=true};
            var sourceRow=new TableLayoutPanel {AutoSize=true,Dock=DockStyle.Fill,ColumnCount=2};
            sourceRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));sourceRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            sourceRow.Controls.Add(source,0,0);sourceRow.Controls.Add(browse,1,0);
            AddRow(layout,1,"TitanTools save",sourceRow);AddRow(layout,2,"Character",character);AddRow(layout,3,"Device key",key);
            layout.Controls.Add(keyHint,1,4);
            var link=new LinkLabel {Text="Request or collect a key in Profession Hub",AutoSize=true,Padding=new Padding(3,3,0,5)};
            layout.Controls.Add(link,1,5);
            layout.Controls.Add(collector,1,6);
            var actions=new FlowLayoutPanel {AutoSize=true,Dock=DockStyle.Fill,WrapContents=true};
            actions.Controls.AddRange(new Control[]{pair,sync,toggle,upgrade});
            layout.Controls.Add(actions,0,7);layout.SetColumnSpan(actions,2);
            layout.Controls.Add(status,0,8);layout.SetColumnSpan(status,2);
            var caption=new Label {Text="Last sync report",AutoSize=true};
            layout.Controls.Add(caption,0,9);layout.SetColumnSpan(caption,2);
            layout.Controls.Add(report,0,10);layout.SetColumnSpan(report,2);
            Controls.Add(layout);
            source.SelectedIndexChanged+=delegate { LoadCharacters(); };
            browse.Click+=delegate {
                using(var picker=new OpenFileDialog {Filter="TitanTools SavedVariables (TitanTools.lua)|TitanTools.lua",CheckFileExists=true}) {
                    if(picker.ShowDialog(this)==DialogResult.OK) SelectSource(picker.FileName);
                }
            };
            link.LinkClicked+=delegate { using(Process.Start(new ProcessStartInfo(RecipeSync.Website+"#profession-sync"){UseShellExecute=true})){} };
            pair.Click+=async delegate {
                var selected=character.SelectedItem as RecipeCache.Character;
                string file=source.SelectedItem as string, token=key.Text.Trim();
                if(selected==null || !RecipeSync.ValidKey(token)){ShowError("Choose a save and character, then paste the device key from Profession Hub.");return;}
                bool includeGuildCache=collector.Checked;
                key.Clear();
                await RunAction(delegate { RecipeSync.Pair(file,selected.Id,token,includeGuildCache);RecipeSync.Run(); });
            };
            sync.Click+=async delegate { await RunAction(delegate { RecipeSync.Run(); }); };
            toggle.Click+=async delegate { await RunAction(delegate { Scheduler.Toggle(Scheduler.Status().Contains("paused")); }); };
            upgrade.Click+=async delegate { await RunAction(delegate { RecipeSync.Install(); }); };
            Load+=delegate { Discover();RefreshReport(); };
        }

        private static void AddRow(TableLayoutPanel layout,int row,string title,Control control) {
            layout.Controls.Add(new Label {Text=title,AutoSize=true,Margin=new Padding(0,7,8,0)},0,row);
            layout.Controls.Add(control,1,row);
        }
        private void SelectSource(string path) {
            if(!source.Items.Contains(path)) source.Items.Add(path);
            source.SelectedItem=path;
        }
        private void Discover() {
            try {
                foreach(string root in new[]{Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86)}.Where(x=>!String.IsNullOrEmpty(x)).Distinct()) {
                    string folder=Path.Combine(root,@"World of Warcraft\_forever_\WTF\Account");
                    if(!Directory.Exists(folder)) continue;
                    foreach(string dir in Directory.GetDirectories(folder)) {
                        string file=Path.Combine(dir,@"SavedVariables\TitanTools.lua");
                        if(File.Exists(file) && !source.Items.Contains(file)) source.Items.Add(file);
                    }
                }
                var existing=RecipeSync.ReadSettings();
                if(existing!=null && File.Exists(existing.source)) {
                    collector.Checked=existing.includeGuildCache;
                    SelectSource(existing.source);
                    foreach(RecipeCache.Character option in character.Items) if(option.Id==existing.owner){character.SelectedItem=option;break;}
                } else if(source.Items.Count>0) source.SelectedIndex=0;
            } catch(Exception error) { ShowError(error.Message); }
        }
        private void LoadCharacters() {
            character.Items.Clear();
            try {
                var cache=new RecipeCache((string)source.SelectedItem,false);
                character.Items.AddRange(cache.Characters());
                if(character.Items.Count>0) character.SelectedIndex=0;
            } catch(Exception error){ShowError(error.Message);}
        }
        private async Task RunAction(Action action) {
            pair.Enabled=sync.Enabled=toggle.Enabled=upgrade.Enabled=false;
            try { await Task.Run(action);RefreshReport(); }
            catch(Exception error) { ShowError(error.Message); }
            finally { pair.Enabled=sync.Enabled=toggle.Enabled=upgrade.Enabled=true; }
        }
        private void RefreshReport() {
            try {
                var existing=RecipeSync.ReadSettings();
                keyHint.Text=existing==null || String.IsNullOrEmpty(existing.protectedKey)
                    ? "Enter an approved device key to pair this PC."
                    : "This PC is already paired. Enter a key only to replace it.";
                status.Text=Scheduler.Status();
                var latest=RecipeSync.ReadReport();
                sync.Enabled=toggle.Enabled=upgrade.Enabled=existing!=null;
                if(latest==null){report.Text="No sync report yet.";return;}
                var text=new StringBuilder();
                if(!String.IsNullOrEmpty(latest.error)) text.AppendLine(latest.error);
                if(latest.result!=null) {
                    text.AppendLine("Last upload "+DateTimeOffset.Parse(latest.lastSuccess,CultureInfo.InvariantCulture).ToLocalTime().ToString("g"));
                    text.AppendLine(latest.result.saved+" saved, "+latest.result.unchanged+" unchanged, "+latest.result.held+" held for review.");
                    foreach(var row in latest.result.skipped) text.AppendLine(row.character+" · "+ProfessionName(row.profession)+" · "+row.reason);
                }
                report.Text=text.ToString();
            } catch(Exception error){ShowError(error.Message);}
        }
        private static string ProfessionName(int id) {
            switch(id){case 129:return "First Aid";case 164:return "Blacksmithing";case 165:return "Leatherworking";case 171:return "Alchemy";case 185:return "Cooking";case 186:return "Mining";case 197:return "Tailoring";case 202:return "Engineering";case 333:return "Enchanting";default:return "Profession "+id;}
        }
        private void ShowError(string message) { status.Text=message; }
    }
}
