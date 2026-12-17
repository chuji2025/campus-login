using System; using System.Drawing; using System.IO; using System.Threading; using System.Threading.Tasks; using System.Windows.Forms; using System.Security;
using System.Runtime.InteropServices;
namespace CampusLogin {
    public sealed class MainForm:Form {
        [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr handle,int command);
        private readonly ConfigurationStore store;
        private readonly StartupRegistration registration;
        private readonly LoginCoordinator coordinator;
        private readonly ActivityLog log;
        private readonly CancellationTokenSource lifetime=new CancellationTokenSource();
        private readonly TextBox student=new TextBox{Name="student"};
        private readonly TextBox password=new TextBox{Name="password",UseSystemPasswordChar=true};
        private readonly ComboBox carrier=new ComboBox{Name="carrier",DropDownStyle=ComboBoxStyle.DropDownList};
        private readonly ComboBox windowMode=new ComboBox{Name="windowMode",DropDownStyle=ComboBoxStyle.DropDownList};
        private readonly NumericUpDown startupHotspotDelay=new NumericUpDown{Name="startupHotspotDelay",Minimum=0,Maximum=120,Value=30};
        private readonly CheckBox autoStart=new CheckBox{Name="autoStart",Text="进入 Windows 桌面后自动登录",AutoSize=true};
        private readonly CheckBox enableHotspot=new CheckBox{Name="enableHotspot",Text="联网后开启移动热点（可选）",AutoSize=true};
        private readonly CheckBox suppressBrowser=new CheckBox{Name="suppressBrowser",Text="开机时临时屏蔽 Windows 自动弹出的浏览器登录页（需管理员授权一次）",AutoSize=true,MaximumSize=new Size(440,0)};
        private readonly PortalGuardMarker portalGuard;
        private readonly Label status=new Label{Name="status",AutoSize=true,Text="首次使用，请填写学号、密码并选择运营商。",MaximumSize=new Size(440,0)};
        private readonly Button login=new Button{Name="login",Text="保存并登录",AutoSize=true};
        private readonly Button save=new Button{Name="save",Text="保存设置",AutoSize=true};
        private readonly TableLayoutPanel inputs=new TableLayoutPanel{ColumnCount=1,AutoSize=true,Dock=DockStyle.Top};
        private bool automatic,scheduled,manuallyRevealed,busy,closing,resourcesDisposed;
        private int operationId;
        private LoginSettings loaded;
        public MainForm(ConfigurationStore store,StartupRegistration startup,LoginCoordinator coordinator,bool automatic,ActivityLog log=null) {
            this.log=log??ActivityLog.Disabled;
            this.store=store;registration=startup;this.coordinator=coordinator;this.automatic=automatic;manuallyRevealed=!automatic;
            portalGuard=new PortalGuardMarker(store.Directory);
            Text="校园网登录 · CampusLogin"; try {var icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);if(icon!=null)Icon=icon;} catch(Exception) { } Font=new Font("Microsoft YaHei UI",10F); BackColor=Color.FromArgb(246,248,252);
            AutoScaleDimensions=new SizeF(96F,96F); AutoScaleMode=AutoScaleMode.Dpi;
            ClientSize=new Size(510,710); MinimumSize=new Size(470,690); StartPosition=FormStartPosition.CenterScreen; MaximizeBox=false;
            var layout=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,Padding=new Padding(28,22,28,20),AutoScroll=true};
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            var title=new Label{Text="校园网登录 · CampusLogin",Font=new Font(Font.FontFamily,21,FontStyle.Bold),AutoSize=true,Margin=new Padding(0,0,0,6),ForeColor=Color.FromArgb(25,36,60)};
            layout.Controls.Add(title); layout.Controls.Add(new Label{Text="设置一次，进入桌面后自动连接。",AutoSize=true,ForeColor=Color.FromArgb(100,112,132),Margin=new Padding(0,0,0,22)});
            inputs.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            AddField("学号",student);
            var passwordRow=new TableLayoutPanel{ColumnCount=2,AutoSize=true,Dock=DockStyle.Top,Margin=Padding.Empty};
            passwordRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));passwordRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,75));
            password.Dock=DockStyle.Top;
            var show=new CheckBox{Text="显示",AutoSize=true,Margin=new Padding(10,5,0,0)};show.CheckedChanged+=(s,e)=>password.UseSystemPasswordChar=!show.Checked;
            passwordRow.Controls.Add(password,0,0);passwordRow.Controls.Add(show,1,0);AddField("密码",passwordRow);
            carrier.Items.AddRange(new object[]{"校园网","中国移动","中国联通","中国电信"});carrier.SelectedIndex=-1;AddField("运营商",carrier);
            windowMode.Items.AddRange(new object[]{"全程静默（不弹窗）","仅登录失败时显示","显示登录窗口"});windowMode.SelectedIndex=0;AddField("开机时的窗口显示方式",windowMode);
            autoStart.Margin=new Padding(0,6,0,8); suppressBrowser.Margin=new Padding(0,0,0,8); enableHotspot.Margin=new Padding(0,0,0,14); inputs.Controls.Add(autoStart);inputs.Controls.Add(suppressBrowser);inputs.Controls.Add(enableHotspot);
            AddField("开机热点延迟（秒，联网后开始计时）",startupHotspotDelay);
            startupHotspotDelay.Enabled=false;enableHotspot.CheckedChanged+=(s,e)=>startupHotspotDelay.Enabled=enableHotspot.Checked;
            layout.Controls.Add(inputs);
            var buttons=new FlowLayoutPanel{AutoSize=true,Dock=DockStyle.Top,WrapContents=false,Margin=new Padding(0,2,0,18)};
            login.BackColor=Color.FromArgb(44,89,216);login.ForeColor=Color.White;login.FlatStyle=FlatStyle.Flat;login.FlatAppearance.BorderSize=0;login.Padding=new Padding(20,8,20,8);login.Margin=new Padding(0,0,12,0);
            save.BackColor=Color.White;save.FlatStyle=FlatStyle.Flat;save.FlatAppearance.BorderColor=Color.FromArgb(212,218,228);save.Padding=new Padding(15,8,15,8);save.Margin=Padding.Empty;
            buttons.Controls.Add(login);buttons.Controls.Add(save);layout.Controls.Add(buttons);
            status.ForeColor=Color.FromArgb(74,91,119);status.Margin=new Padding(0,0,0,14);status.Dock=DockStyle.Top;layout.Controls.Add(status);
            layout.Controls.Add(new Label{Text="适用于本校校园网 · 密码在当前 Windows 用户下加密保存",AutoSize=true,Font=new Font(Font.FontFamily,8.5F),ForeColor=Color.FromArgb(117,127,145),MaximumSize=new Size(440,0),Margin=Padding.Empty});
            Controls.Add(layout);AcceptButton=login;
            student.Leave+=(s,e)=>NormalizeAccountQuietly();
            login.Click+=async(s,e)=>await RunLoginAsync(false);
            save.Click+=(s,e)=> {try {SaveSettings();SetStatus("设置已保存。"+(autoStart.Checked?"进入桌面后将自动登录。":"开机自动登录已关闭。"),false);}catch(Exception ex){ShowFailure(ex);}};
            FormClosing+=(s,e)=>{this.log.Write(ActivityEvent.WindowClosing);closing=true;lifetime.Cancel();};
            try {
                loaded=store.Load();
                this.log.Write(loaded==null?ActivityEvent.ConfigurationMissing:ActivityEvent.ConfigurationLoaded);
                this.log.WindowMode(loaded==null?StartupWindowMode.Silent:loaded.WindowMode);
                if(loaded!=null) {student.Text=loaded.StudentId;password.Text=loaded.Password;carrier.SelectedIndex=(int)loaded.Carrier;enableHotspot.Checked=loaded.EnableHotspot;windowMode.SelectedIndex=(int)loaded.WindowMode;startupHotspotDelay.Value=loaded.StartupHotspotDelaySeconds;}
                autoStart.Checked=registration.IsEnabled(Application.ExecutablePath);
                suppressBrowser.Checked=portalGuard.IsInstalled;
                this.log.Write(autoStart.Checked?ActivityEvent.StartupEnabled:ActivityEvent.StartupDisabled);
                if(loaded!=null)SetStatus("设置已载入，可以登录。",false);
            } catch(Exception ex) {this.log.Failure(ActivityEvent.ConfigurationFailed,ex);loaded=null;ShowFailure(ex);}
        }
        private void AddField(string label,Control control) {
            inputs.Controls.Add(new Label{Text=label,AutoSize=true,Margin=new Padding(0,0,0,6),ForeColor=Color.FromArgb(49,62,84)});
            control.Dock=DockStyle.Top;control.Margin=new Padding(0,0,0,14);inputs.Controls.Add(control);
        }
        protected override void SetVisibleCore(bool value) {
            if(automatic&&!manuallyRevealed&&value) {
                base.SetVisibleCore(loaded!=null&&loaded.WindowMode==StartupWindowMode.Always);
                if(!scheduled) {scheduled=true;log.Write(ActivityEvent.AutomaticLoginScheduled);if(!IsHandleCreated)CreateHandle();BeginInvoke(new Action(async()=>await RunLoginAsync(true)));}
                return;
            }
            base.SetVisibleCore(value);
        }
        private void NormalizeAccountQuietly() { try { var c=carrier.SelectedIndex<0?Carrier.Campus:(Carrier)carrier.SelectedIndex;string text=student.Text;student.Text=AccountRules.Normalize(text,ref c);if(text.Contains("@"))carrier.SelectedIndex=(int)c; } catch(ArgumentException) { } }
        private LoginSettings ReadInputs() {
            var c=carrier.SelectedIndex<0?(Carrier)(-1):(Carrier)carrier.SelectedIndex;
            string id=AccountRules.Normalize(student.Text,ref c);
            var s=new LoginSettings{StudentId=id,Password=password.Text,Carrier=c,AutoStart=autoStart.Checked,EnableHotspot=enableHotspot.Checked,WindowMode=(StartupWindowMode)windowMode.SelectedIndex,StartupHotspotDelaySeconds=(int)startupHotspotDelay.Value};
            AccountRules.Validate(s);student.Text=id;carrier.SelectedIndex=(int)c;return s;
        }
        private LoginSettings SaveSettings() {
            var s=ReadInputs();store.Save(s);
            try {registration.SetEnabled(s.AutoStart,Application.ExecutablePath);autoStart.Checked=registration.IsEnabled(Application.ExecutablePath);if(autoStart.Checked!=s.AutoStart)throw new InvalidOperationException();}
            catch(Exception ex) { if(ex is UnauthorizedAccessException||ex is IOException||ex is SecurityException||ex is InvalidOperationException) {try{autoStart.Checked=registration.IsEnabled(Application.ExecutablePath);}catch{autoStart.Checked=false;}throw new ConfigurationException("账号设置已保存，但自启设置未能更新。请检查 Windows 启动应用设置。");}throw; }
            bool wanted=suppressBrowser.Checked;
            if(portalGuard.NeedsInstall(wanted,Application.ExecutablePath)) {
                bool changed=wanted?PortalGuardLauncher.Install(Application.ExecutablePath,log):PortalGuardLauncher.Uninstall(Application.ExecutablePath,log);
                if(!changed) {suppressBrowser.Checked=portalGuard.IsInstalled;throw new ConfigurationException(wanted?"账号设置已保存，但创建系统计划任务失败（可能需要管理员权限，或任务计划程序拒绝），未启用。详见 %ProgramData%\\CampusLogin\\logs\\portal-guard-error.txt。":"账号设置已保存，但未能取消屏蔽浏览器登录页，请稍后重试。");}
                if(wanted)portalGuard.Mark(Application.ExecutablePath);else portalGuard.Clear();
            }
            loaded=s;return s;
        }
        public async Task RunLoginAsync(bool startup){
            if(busy||closing)return;busy=true;int currentOperation=++operationId;SetBusy(true);
            log.Write(startup?ActivityEvent.AutomaticLoginStarted:ActivityEvent.ManualLoginStarted);
            try {
                var s=startup?loaded:SaveSettings();
                if(s==null) {CompleteStartup(LoginResult.Of(LoginState.Rejected,"没有可用的登录设置，请手动打开软件保存。"));return;}
                var progress=new Progress<string>(message=>{if(busy&&operationId==currentOperation&&!closing&&!IsDisposed)SetStatus(message,false);});
                var result=await coordinator.RunAsync(s,startup,progress,lifetime.Token);
                log.Result(result.State);
                if(result.State==LoginState.Online) {
                    bool signalled=PortalGuard.TrySignal(log);
                    if(!signalled&&!startup)TryRestoreLeftoverGuard();
                }
                if(closing)return;
                SetStatus(result.Message+(result.Hotspot==null?"":"\n"+result.Hotspot.Message),result.State!=LoginState.Online);
                if(startup)CompleteStartup(result);
            } catch(OperationCanceledException) {if(!closing){SetStatus("登录已取消。",false);if(startup)CompleteStartup(LoginResult.Of(LoginState.Cancelled,"登录已取消。"));}}
            catch(Exception ex) {log.Failure(ActivityEvent.LoginFailed,ex);if(!closing){ShowFailure(ex);if(startup)CompleteStartup(LoginResult.Of(LoginState.TemporaryFailure,"登录未完成。"));}}
            finally {busy=false;if(!closing&&!IsDisposed)SetBusy(false);}
        }
        private void SetBusy(bool value){inputs.Enabled=!value;login.Enabled=!value;save.Enabled=!value;login.Text=value?"连接中…":"保存并登录";UseWaitCursor=value;}
        private void TryRestoreLeftoverGuard() {
            try {
                var store=new PortalGuardStateStore(PortalGuardPaths.StateFile);
                if(store.Read()==null)return;
                log.Write(ActivityEvent.PortalGuardFallbackRestore);
                PortalGuardLauncher.RestoreNow(log);
            } catch(Exception) { }
        }
        private void SetStatus(string message,bool error){status.Text=message;status.ForeColor=error?Color.FromArgb(163,65,51):Color.FromArgb(49,94,126);}
        private void ShowFailure(Exception ex){SetStatus(ex is ArgumentException||ex is ConfigurationException?ex.Message:"操作未完成，请检查软件目录与 Windows 用户权限后重试。",true);}
        public void Reveal(){if(closing)return;manuallyRevealed=true;automatic=false;ShowInTaskbar=true;Show();ShowWindow(Handle,9);if(WindowState==FormWindowState.Minimized)WindowState=FormWindowState.Normal;Activate();log.Write(ActivityEvent.WindowRevealed);}
        public bool SuppressStartupDialogs {get{return automatic&&!manuallyRevealed&&(loaded==null||loaded.WindowMode==StartupWindowMode.Silent);}}
        private void CompleteStartup(LoginResult result){
            var mode=loaded==null?StartupWindowMode.Silent:loaded.WindowMode;
            if(ShouldExitAfterStartup(result,manuallyRevealed,mode)){log.Write(ActivityEvent.AutomaticExit);Close();}else Reveal();
        }
        public static bool ShouldExitAfterStartup(LoginResult result,bool manuallyRevealed,StartupWindowMode mode=StartupWindowMode.OnLoginFailure){return !manuallyRevealed&&(mode==StartupWindowMode.Silent||(mode==StartupWindowMode.OnLoginFailure&&result.State==LoginState.Online));}
        protected override void Dispose(bool disposing){if(disposing&&!resourcesDisposed){resourcesDisposed=true;closing=true;lifetime.Cancel();lifetime.Dispose();}base.Dispose(disposing);}
    }
}
