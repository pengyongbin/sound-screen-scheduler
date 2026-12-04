#requires -version 5.1
param([switch]$Stop)

<#
    定时静音 / 熄屏助手
    --------------------------------------------------------------
    纯 PowerShell + WinForms 实现，不需要安装 Python、不需要第三方库。
    功能：
      * 到点自动静音 / 到点自动恢复声音（系统默认播放设备）
      * 到点自动熄屏 / 到点自动亮屏
      * 可选生效日：每天 / 工作日 / 周末
      * 可最小化到托盘常驻后台
      * 可选开机自动启动
    配置文件与日志都放在脚本同级目录：config.json、app.log
#>

Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing

$ErrorActionPreference = 'Stop'

# ============================================================
#  路径
# ============================================================
if ($PSScriptRoot) { $script:AppDir = $PSScriptRoot }
else { $script:AppDir = Split-Path -Parent $MyInvocation.MyCommand.Definition }

$script:CfgPath = Join-Path $script:AppDir 'config.json'
$script:LogPath = Join-Path $script:AppDir 'app.log'
$script:FireKeys = @{}
$script:ReallyExit = $false

# ---------- 退出模式：结束所有正在运行的实例 ----------
if ($Stop) {
    $killed = 0
    $procs = Get-CimInstance Win32_Process -Filter "Name='powershell.exe'" -ErrorAction SilentlyContinue
    foreach ($proc in $procs) {
        if ($proc.ProcessId -eq $PID) { continue }
        if ($proc.CommandLine -and $proc.CommandLine -match '(?i)-file\s+"?[^"\s]*SoundScreenScheduler\.ps1') {
            Stop-Process -Id $proc.ProcessId -Force -ErrorAction SilentlyContinue
            $killed++
        }
    }
    Write-Host ('已结束 ' + $killed + ' 个运行中的实例。')
    Start-Sleep -Milliseconds 800
    exit 0
}

# ============================================================
#  内嵌 C#：WASAPI 音量控制 + 显示器开关
# ============================================================
$script:CSharp = @'
using System;
using System.Runtime.InteropServices;

namespace SSS
{
    [ComImport]
    [Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    internal class MMDeviceEnumeratorComObject
    {
    }

    [ComImport]
    [Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int dataFlow, int stateMask, out IntPtr devices);
        [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice device);
    }

    [ComImport]
    [Guid("D666063F-1587-4E43-81F1-B948E807363F")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, int clsCtx, IntPtr activationParams, out IntPtr iface);
        [PreserveSig] int OpenPropertyStore(int access, out IntPtr store);
        [PreserveSig] int GetId(out IntPtr id);
        [PreserveSig] int GetState(out int state);
    }

    [ComImport]
    [Guid("5CDF2C82-841E-4546-9722-0CF74078229A")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAudioEndpointVolume
    {
        [PreserveSig] int RegisterControlChangeNotify(IntPtr pNotify);
        [PreserveSig] int UnregisterControlChangeNotify(IntPtr pNotify);
        [PreserveSig] int GetChannelCount(out int count);
        [PreserveSig] int SetMasterVolumeLevel(float levelDB, ref Guid ctx);
        [PreserveSig] int SetMasterVolumeLevelScalar(float level, ref Guid ctx);
        [PreserveSig] int GetMasterVolumeLevel(out float levelDB);
        [PreserveSig] int GetMasterVolumeLevelScalar(out float level);
        [PreserveSig] int SetChannelVolumeLevel(uint ch, float levelDB, ref Guid ctx);
        [PreserveSig] int SetChannelVolumeLevelScalar(uint ch, float level, ref Guid ctx);
        [PreserveSig] int GetChannelVolumeLevel(uint ch, out float levelDB);
        [PreserveSig] int GetChannelVolumeLevelScalar(uint ch, out float level);
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid ctx);
        [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
    }

    public static class Audio
    {
        private static IAudioEndpointVolume OpenDevice()
        {
            IMMDeviceEnumerator en = (IMMDeviceEnumerator)(new MMDeviceEnumeratorComObject());
            IMMDevice dev;
            int hr = en.GetDefaultAudioEndpoint(0, 1, out dev);
            if (hr != 0) { Marshal.ThrowExceptionForHR(hr); }

            Guid iid = typeof(IAudioEndpointVolume).GUID;
            IntPtr p;
            hr = dev.Activate(ref iid, 23, IntPtr.Zero, out p);
            if (hr != 0) { Marshal.ThrowExceptionForHR(hr); }

            object o = Marshal.GetTypedObjectForIUnknown(p, typeof(IAudioEndpointVolume));
            Marshal.Release(p);
            return (IAudioEndpointVolume)o;
        }

        public static bool IsMuted()
        {
            IAudioEndpointVolume v = OpenDevice();
            bool m;
            int hr = v.GetMute(out m);
            if (hr != 0) { Marshal.ThrowExceptionForHR(hr); }
            return m;
        }

        public static void SetMuted(bool mute)
        {
            IAudioEndpointVolume v = OpenDevice();
            Guid g = Guid.Empty;
            int hr = v.SetMute(mute, ref g);
            if (hr != 0) { Marshal.ThrowExceptionForHR(hr); }
        }
    }

    public static class Screen
    {
        private const uint WM_SYSCOMMAND = 0x0112;
        private const int SC_MONITORPOWER = 0xF170;
        private static readonly IntPtr HWND_BROADCAST = new IntPtr(0xFFFF);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern bool SendNotifyMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern void mouse_event(uint flags, int dx, int dy, uint data, UIntPtr extra);

        private static void BroadcastPowerState(int state)
        {
            // 异步投递：跨线程窗口只入队不等待，任何一个窗口无响应都不会卡住本程序
            SendNotifyMessage(HWND_BROADCAST, WM_SYSCOMMAND, new IntPtr(SC_MONITORPOWER), new IntPtr(state));
        }

        public static void Off()
        {
            BroadcastPowerState(2);
        }

        public static void On()
        {
            BroadcastPowerState(-1);
            mouse_event(0x0001, 1, 0, 0, UIntPtr.Zero);
            mouse_event(0x0001, -1, 0, 0, UIntPtr.Zero);
        }
    }
}
'@

Add-Type -TypeDefinition $script:CSharp -Language CSharp -ErrorAction Stop

# ---------- 单实例检查（进程级互斥体） ----------
$script:InstanceMutex = $null
$script:IsFirstInstance = $true
try {
    $script:InstanceMutex = New-Object System.Threading.Mutex($false, 'Local\SoundScreenScheduler_SSS_SingleInstance')
    $script:IsFirstInstance = $script:InstanceMutex.WaitOne(0)
} catch {
    $script:IsFirstInstance = $true
}

if (-not $script:IsFirstInstance) {
    [void][System.Windows.Forms.MessageBox]::Show(
        '程序已经在后台运行了，请从任务栏右下角的托盘图标打开设置窗口。',
        '定时静音 / 熄屏助手',
        [System.Windows.Forms.MessageBoxButtons]::OK,
        [System.Windows.Forms.MessageBoxIcon]::Information)
    exit 0
}

# ============================================================
#  基础工具
# ============================================================
function Write-Log {
    param([string]$Message)
    try {
        $line = (Get-Date).ToString('yyyy-MM-dd HH:mm:ss') + '  ' + $Message
        Add-Content -LiteralPath $script:LogPath -Value $line -Encoding UTF8 -ErrorAction SilentlyContinue
    } catch { }
}

function Get-HHmm {
    param([datetime]$Value)
    return $Value.ToString('HH:mm', [System.Globalization.CultureInfo]::InvariantCulture)
}

function Parse-HHmm {
    param([string]$Text)
    try {
        return [datetime]::ParseExact($Text, 'HH:mm', [System.Globalization.CultureInfo]::InvariantCulture)
    } catch {
        return [datetime]::Today
    }
}

function Get-DayName {
    param([System.DayOfWeek]$Value)
    switch ([int]$Value) {
        0 { return '周日' }
        1 { return '周一' }
        2 { return '周二' }
        3 { return '周三' }
        4 { return '周四' }
        5 { return '周五' }
        6 { return '周六' }
    }
    return ''
}

function Get-DayAllowed {
    param([int]$DayOfWeek)
    $mode = [int]$script:Cfg.days
    $isWeekend = ($DayOfWeek -eq 0 -or $DayOfWeek -eq 6)
    if ($mode -eq 1) { return (-not $isWeekend) }
    if ($mode -eq 2) { return $isWeekend }
    return $true
}

# ============================================================
#  配置
# ============================================================
function New-DefaultConfig {
    return [pscustomobject]@{
        muteEnabled   = $true
        muteTime      = '23:00'
        unmuteTime    = '07:00'
        screenEnabled = $true
        screenOffTime = '23:10'
        screenOnTime  = '07:00'
        days          = 0
        autoStart     = $false
        syncOnStart   = $true
    }
}

function Read-Config {
    $cfg = New-DefaultConfig
    if (Test-Path -LiteralPath $script:CfgPath) {
        try {
            $raw = Get-Content -LiteralPath $script:CfgPath -Raw -Encoding UTF8
            if ($raw -and $raw.Trim().Length -gt 0) {
                $json = $raw | ConvertFrom-Json
                foreach ($prop in $cfg.PSObject.Properties) {
                    $val = $json.$($prop.Name)
                    if ($null -ne $val) {
                        if ($prop.Name -eq 'days') { $prop.Value = [int]$val }
                        elseif ($prop.Name -eq 'autoStart' -or $prop.Name -eq 'syncOnStart' -or
                                $prop.Name -eq 'muteEnabled' -or $prop.Name -eq 'screenEnabled') { $prop.Value = [bool]$val }
                        else { $prop.Value = [string]$val }
                    }
                }
            }
        } catch {
            Write-Log ('配置读取失败: ' + $_.Exception.Message)
        }
    }
    return $cfg
}

function Save-Config {
    param($Cfg)
    try {
        $text = $Cfg | ConvertTo-Json -Depth 4
        Set-Content -LiteralPath $script:CfgPath -Value $text -Encoding UTF8
    } catch {
        Write-Log ('配置保存失败: ' + $_.Exception.Message)
    }
}

# ============================================================
#  动作
# ============================================================
function Set-Muted {
    param([bool]$Mute)
    try {
        [SSS.Audio]::SetMuted($Mute)
        Write-Log ('静音状态设置为 ' + $Mute)
        return $true
    } catch {
        Write-Log ('静音操作失败: ' + $_.Exception.Message)
        return $false
    }
}

function Set-ScreenOff {
    try {
        [SSS.Screen]::Off()
        Write-Log '执行熄屏'
        return $true
    } catch {
        Write-Log ('熄屏失败: ' + $_.Exception.Message)
        return $false
    }
}

function Set-ScreenOn {
    try {
        [SSS.Screen]::On()
        Write-Log '执行亮屏'
        return $true
    } catch {
        Write-Log ('亮屏失败: ' + $_.Exception.Message)
        return $false
    }
}

function Get-InWindow {
    param([datetime]$Now, [string]$StartText, [string]$EndText)
    $s = Parse-HHmm $StartText
    $e = Parse-HHmm $EndText
    $start = $Now.Date.AddHours($s.Hour).AddMinutes($s.Minute)
    $end = $Now.Date.AddHours($e.Hour).AddMinutes($e.Minute)
    if ($start -eq $end) { return $false }
    if ($start -lt $end) { return ($Now -ge $start -and $Now -lt $end) }
    if ($Now -ge $start) { return $true }
    if ($Now -lt $end) { return $true }
    return $false
}

# ============================================================
#  状态栏
# ============================================================
function Get-NextEvent {
    $now = Get-Date
    $items = @()
    if ($script:Cfg.muteEnabled) {
        $items += [pscustomobject]@{ label = '静音'; hhmm = $script:Cfg.muteTime }
        $items += [pscustomobject]@{ label = '恢复声音'; hhmm = $script:Cfg.unmuteTime }
    }
    if ($script:Cfg.screenEnabled) {
        $items += [pscustomobject]@{ label = '熄屏'; hhmm = $script:Cfg.screenOffTime }
        $items += [pscustomobject]@{ label = '亮屏'; hhmm = $script:Cfg.screenOnTime }
    }
    if ($items.Count -eq 0) { return '无（所有计划均未启用）' }

    $best = $null
    $bestLabel = ''
    foreach ($it in $items) {
        $t = Parse-HHmm $it.hhmm
        $cand = $now.Date.AddHours($t.Hour).AddMinutes($t.Minute)
        $guard = 0
        while (($cand -lt $now -or -not (Get-DayAllowed ([int]$cand.DayOfWeek))) -and $guard -lt 14) {
            $cand = $cand.AddDays(1)
            $guard++
        }
        if ($null -eq $best -or $cand -lt $best) {
            $best = $cand
            $bestLabel = $it.label
        }
    }

    $diff = $best - $now
    $hours = [int][math]::Floor($diff.TotalHours)
    $mins = $diff.Minutes
    return ($bestLabel + ' @ ' + $best.ToString('MM-dd HH:mm') + '（约 ' + $hours + ' 小时 ' + $mins + ' 分后）')
}

function Update-Status {
    param([string]$Note = '')
    if ($null -eq $script:lblStatus) { return }
    $now = Get-Date
    $dayMode = @('每天', '工作日', '周末')
    $lines = @()
    $lines += ('当前时间：' + $now.ToString('yyyy-MM-dd HH:mm:ss') + '  ' + (Get-DayName $now.DayOfWeek))
    $lines += ('生效日：' + $dayMode[[int]$script:Cfg.days])

    if ($script:Cfg.muteEnabled) {
        $lines += ('声音：' + $script:Cfg.muteTime + ' 静音  →  ' + $script:Cfg.unmuteTime + ' 恢复')
    } else {
        $lines += '声音：未启用'
    }
    if ($script:Cfg.screenEnabled) {
        $lines += ('屏幕：' + $script:Cfg.screenOffTime + ' 熄屏  →  ' + $script:Cfg.screenOnTime + ' 亮屏')
    } else {
        $lines += '屏幕：未启用'
    }

    $lines += ('下一次：' + (Get-NextEvent))
    if ($Note) { $lines += ('提示：' + $Note) }
    $script:lblStatus.Text = ($lines -join "`r`n")
}

# ============================================================
#  定时触发
# ============================================================
function Test-Tick {
    $now = Get-Date
    $today = $now.ToString('yyyy-MM-dd')
    $hm = Get-HHmm $now

    foreach ($k in @($script:FireKeys.Keys)) {
        if (-not $k.StartsWith($today)) { $script:FireKeys.Remove($k) | Out-Null }
    }

    if (-not (Get-DayAllowed ([int]$now.DayOfWeek))) { return }

    $plan = @()
    if ($script:Cfg.muteEnabled) {
        $plan += [pscustomobject]@{ key = 'Mute'; label = '静音'; time = $script:Cfg.muteTime }
        $plan += [pscustomobject]@{ key = 'Unmute'; label = '恢复声音'; time = $script:Cfg.unmuteTime }
    }
    if ($script:Cfg.screenEnabled) {
        $plan += [pscustomobject]@{ key = 'ScreenOff'; label = '熄屏'; time = $script:Cfg.screenOffTime }
        $plan += [pscustomobject]@{ key = 'ScreenOn'; label = '亮屏'; time = $script:Cfg.screenOnTime }
    }

    foreach ($p in $plan) {
        if ($p.time -ne $hm) { continue }
        $fireKey = $today + '|' + $p.key
        if ($script:FireKeys.ContainsKey($fireKey)) { continue }
        $script:FireKeys[$fireKey] = $true

        Write-Log ('触发 ' + $p.key + ' @ ' + $hm)
        switch ($p.key) {
            'Mute'      { [void](Set-Muted $true) }
            'Unmute'    { [void](Set-Muted $false) }
            'ScreenOff' { [void](Set-ScreenOff) }
            'ScreenOn'  { [void](Set-ScreenOn) }
        }
        Update-Status ('已执行「' + $p.label + '」' + $hm)
    }
}

function Invoke-StartSync {
    if (-not $script:Cfg.syncOnStart) { return }
    $now = Get-Date
    if ($script:Cfg.muteEnabled) {
        $inWindow = Get-InWindow $now $script:Cfg.muteTime $script:Cfg.unmuteTime
        $currentlyMuted = $false
        try { $currentlyMuted = [SSS.Audio]::IsMuted() } catch { }
        if ($inWindow -and -not $currentlyMuted) {
            [void](Set-Muted $true)
            Write-Log '启动校正：当前处于静音时段，已静音'
        } elseif (-not $inWindow -and $currentlyMuted) {
            [void](Set-Muted $false)
            Write-Log '启动校正：当前不在静音时段，已恢复声音'
        }
    }
}

# ============================================================
#  开机自启
# ============================================================
function Set-AutoStart {
    param([bool]$Enabled)
    $runKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
    $name = 'SoundScreenScheduler'
    $ps1 = Join-Path $script:AppDir 'SoundScreenScheduler.ps1'
    $cmd = 'powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -WindowStyle Hidden -File "' + $ps1 + '"'
    try {
        if ($Enabled) {
            if (-not (Test-Path $runKey)) { New-Item -Path $runKey -Force | Out-Null }
            Set-ItemProperty -Path $runKey -Name $name -Value $cmd
            Write-Log '已写入开机自启'
        } else {
            Remove-ItemProperty -Path $runKey -Name $name -ErrorAction SilentlyContinue
            Write-Log '已移除开机自启'
        }
    } catch {
        Write-Log ('开机自启设置失败: ' + $_.Exception.Message)
    }
}

function Test-AutoStart {
    $runKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
    try {
        $v = Get-ItemProperty -Path $runKey -Name 'SoundScreenScheduler' -ErrorAction Stop
        return [bool]$v
    } catch {
        return $false
    }
}

# ============================================================
#  界面
# ============================================================
[System.Windows.Forms.Application]::EnableVisualStyles()
[System.Windows.Forms.Application]::SetCompatibleTextRenderingDefault($false)

$script:Cfg = Read-Config

$script:form = New-Object System.Windows.Forms.Form
$script:form.Text = '定时静音 / 熄屏助手'
$script:form.ClientSize = New-Object System.Drawing.Size(560, 500)
$script:form.StartPosition = 'CenterScreen'
$script:form.FormBorderStyle = 'FixedSingle'
$script:form.MaximizeBox = $false
$script:form.Icon = [System.Drawing.SystemIcons]::Application
$script:form.Font = New-Object System.Drawing.Font('Microsoft YaHei UI', 9)

$lblTitle = New-Object System.Windows.Forms.Label
$lblTitle.Text = '定时静音 / 熄屏'
$lblTitle.Font = New-Object System.Drawing.Font('Microsoft YaHei UI', 14, [System.Drawing.FontStyle]::Bold)
$lblTitle.SetBounds(20, 14, 400, 32)
$script:form.Controls.Add($lblTitle)

# ---------- 声音分组 ----------
$grpSound = New-Object System.Windows.Forms.GroupBox
$grpSound.Text = '声音'
$grpSound.SetBounds(20, 54, 520, 120)
$script:form.Controls.Add($grpSound)

$script:chkMute = New-Object System.Windows.Forms.CheckBox
$script:chkMute.Text = '启用定时静音'
$script:chkMute.SetBounds(16, 22, 300, 22)
$script:chkMute.Checked = [bool]$script:Cfg.muteEnabled
$grpSound.Controls.Add($script:chkMute)

$lblMuteIn = New-Object System.Windows.Forms.Label
$lblMuteIn.Text = '静音时间'
$lblMuteIn.SetBounds(16, 56, 76, 20)
$grpSound.Controls.Add($lblMuteIn)

$script:dtMute = New-Object System.Windows.Forms.DateTimePicker
$script:dtMute.Format = [System.Windows.Forms.DateTimePickerFormat]::Custom
$script:dtMute.CustomFormat = 'HH:mm'
$script:dtMute.ShowUpDown = $true
$script:dtMute.SetBounds(96, 52, 90, 24)
$script:dtMute.Value = Parse-HHmm $script:Cfg.muteTime
$grpSound.Controls.Add($script:dtMute)

$lblUnmuteIn = New-Object System.Windows.Forms.Label
$lblUnmuteIn.Text = '恢复时间'
$lblUnmuteIn.SetBounds(200, 56, 76, 20)
$grpSound.Controls.Add($lblUnmuteIn)

$script:dtUnmute = New-Object System.Windows.Forms.DateTimePicker
$script:dtUnmute.Format = [System.Windows.Forms.DateTimePickerFormat]::Custom
$script:dtUnmute.CustomFormat = 'HH:mm'
$script:dtUnmute.ShowUpDown = $true
$script:dtUnmute.SetBounds(280, 52, 90, 24)
$script:dtUnmute.Value = Parse-HHmm $script:Cfg.unmuteTime
$grpSound.Controls.Add($script:dtUnmute)

$script:btnMuteNow = New-Object System.Windows.Forms.Button
$script:btnMuteNow.Text = '切换静音'
$script:btnMuteNow.SetBounds(420, 50, 84, 28)
$grpSound.Controls.Add($script:btnMuteNow)

$lblSoundHint = New-Object System.Windows.Forms.Label
$lblSoundHint.Text = '提示：静音时间晚于恢复时间表示跨夜，例如 23:00 静音、07:00 恢复。'
$lblSoundHint.ForeColor = [System.Drawing.Color]::DimGray
$lblSoundHint.SetBounds(16, 86, 490, 20)
$grpSound.Controls.Add($lblSoundHint)

# ---------- 屏幕分组 ----------
$grpScreen = New-Object System.Windows.Forms.GroupBox
$grpScreen.Text = '屏幕'
$grpScreen.SetBounds(20, 186, 520, 120)
$script:form.Controls.Add($grpScreen)

$script:chkScreen = New-Object System.Windows.Forms.CheckBox
$script:chkScreen.Text = '启用定时熄屏'
$script:chkScreen.SetBounds(16, 22, 300, 22)
$script:chkScreen.Checked = [bool]$script:Cfg.screenEnabled
$grpScreen.Controls.Add($script:chkScreen)

$lblOffIn = New-Object System.Windows.Forms.Label
$lblOffIn.Text = '熄屏时间'
$lblOffIn.SetBounds(16, 56, 76, 20)
$grpScreen.Controls.Add($lblOffIn)

$script:dtOff = New-Object System.Windows.Forms.DateTimePicker
$script:dtOff.Format = [System.Windows.Forms.DateTimePickerFormat]::Custom
$script:dtOff.CustomFormat = 'HH:mm'
$script:dtOff.ShowUpDown = $true
$script:dtOff.SetBounds(96, 52, 90, 24)
$script:dtOff.Value = Parse-HHmm $script:Cfg.screenOffTime
$grpScreen.Controls.Add($script:dtOff)

$lblOnIn = New-Object System.Windows.Forms.Label
$lblOnIn.Text = '亮屏时间'
$lblOnIn.SetBounds(200, 56, 76, 20)
$grpScreen.Controls.Add($lblOnIn)

$script:dtOn = New-Object System.Windows.Forms.DateTimePicker
$script:dtOn.Format = [System.Windows.Forms.DateTimePickerFormat]::Custom
$script:dtOn.CustomFormat = 'HH:mm'
$script:dtOn.ShowUpDown = $true
$script:dtOn.SetBounds(280, 52, 90, 24)
$script:dtOn.Value = Parse-HHmm $script:Cfg.screenOnTime
$grpScreen.Controls.Add($script:dtOn)

$script:btnOffNow = New-Object System.Windows.Forms.Button
$script:btnOffNow.Text = '立即熄屏'
$script:btnOffNow.SetBounds(420, 50, 84, 28)
$grpScreen.Controls.Add($script:btnOffNow)

$lblScreenHint = New-Object System.Windows.Forms.Label
$lblScreenHint.Text = '提示：熄屏只关闭显示器，程序继续运行；有鼠标键盘活动会自然唤醒。'
$lblScreenHint.ForeColor = [System.Drawing.Color]::DimGray
$lblScreenHint.SetBounds(16, 86, 490, 20)
$grpScreen.Controls.Add($lblScreenHint)

# ---------- 通用选项 ----------
$lblDays = New-Object System.Windows.Forms.Label
$lblDays.Text = '生效日'
$lblDays.SetBounds(24, 322, 56, 20)
$script:form.Controls.Add($lblDays)

$script:cboDays = New-Object System.Windows.Forms.ComboBox
$script:cboDays.DropDownStyle = [System.Windows.Forms.ComboBoxStyle]::DropDownList
$script:cboDays.Items.AddRange(@('每天', '工作日（周一至周五）', '周末（周六日）'))
$script:cboDays.SetBounds(84, 318, 180, 24)
$script:form.Controls.Add($script:cboDays)
$idx = [int]$script:Cfg.days
if ($idx -lt 0 -or $idx -gt 2) { $idx = 0 }
$script:cboDays.SelectedIndex = $idx

$script:chkAutoStart = New-Object System.Windows.Forms.CheckBox
$script:chkAutoStart.Text = '开机自动启动'
$script:chkAutoStart.SetBounds(290, 320, 160, 22)
$script:chkAutoStart.Checked = Test-AutoStart
$script:form.Controls.Add($script:chkAutoStart)

$script:chkSync = New-Object System.Windows.Forms.CheckBox
$script:chkSync.Text = '启动时按当前时段校正静音状态'
$script:chkSync.SetBounds(24, 350, 320, 22)
$script:chkSync.Checked = [bool]$script:Cfg.syncOnStart
$script:form.Controls.Add($script:chkSync)

$script:btnSave = New-Object System.Windows.Forms.Button
$script:btnSave.Text = '保存并应用'
$script:btnSave.SetBounds(20, 382, 130, 34)
$script:form.Controls.Add($script:btnSave)

$script:btnHide = New-Object System.Windows.Forms.Button
$script:btnHide.Text = '最小化到托盘'
$script:btnHide.SetBounds(162, 382, 130, 34)
$script:form.Controls.Add($script:btnHide)

$script:lblStatus = New-Object System.Windows.Forms.Label
$script:lblStatus.SetBounds(20, 428, 520, 60)
$script:lblStatus.BorderStyle = [System.Windows.Forms.BorderStyle]::FixedSingle
$script:lblStatus.TextAlign = [System.Drawing.ContentAlignment]::MiddleLeft
$script:lblStatus.Padding = New-Object System.Windows.Forms.Padding(6)
$script:form.Controls.Add($script:lblStatus)

# ============================================================
#  托盘
# ============================================================
$script:tray = New-Object System.Windows.Forms.NotifyIcon
$script:tray.Icon = [System.Drawing.SystemIcons]::Application
$script:tray.Text = '定时静音 / 熄屏助手'
$script:tray.Visible = $true

$trayMenu = New-Object System.Windows.Forms.ContextMenuStrip
$miShow = $trayMenu.Items.Add('显示主界面')
$miMute = $trayMenu.Items.Add('切换静音')
$miOff = $trayMenu.Items.Add('立即熄屏')
[void]$trayMenu.Items.Add('-')
$miExit = $trayMenu.Items.Add('退出')
$script:tray.ContextMenuStrip = $trayMenu

# ============================================================
#  事件
# ============================================================
$script:btnMuteNow.Add_Click({
    try {
        $cur = [SSS.Audio]::IsMuted()
        [SSS.Audio]::SetMuted(-not $cur)
        if ($cur) { Update-Status '手动：已取消静音' } else { Update-Status '手动：已静音' }
    } catch {
        [void][System.Windows.Forms.MessageBox]::Show('无法控制系统音量：' + $_.Exception.Message, '提示')
    }
})

$script:btnOffNow.Add_Click({
    [void](Set-ScreenOff)
    Update-Status '手动：已熄屏'
})

$script:btnSave.Add_Click({
    $script:Cfg.muteEnabled = $script:chkMute.Checked
    $script:Cfg.muteTime = Get-HHmm $script:dtMute.Value
    $script:Cfg.unmuteTime = Get-HHmm $script:dtUnmute.Value
    $script:Cfg.screenEnabled = $script:chkScreen.Checked
    $script:Cfg.screenOffTime = Get-HHmm $script:dtOff.Value
    $script:Cfg.screenOnTime = Get-HHmm $script:dtOn.Value
    $script:Cfg.days = [int]$script:cboDays.SelectedIndex
    $script:Cfg.autoStart = $script:chkAutoStart.Checked
    $script:Cfg.syncOnStart = $script:chkSync.Checked

    Save-Config $script:Cfg
    Set-AutoStart ([bool]$script:Cfg.autoStart)
    $script:FireKeys.Clear()
    Update-Status '配置已保存并生效'
})

$script:btnHide.Add_Click({
    $script:form.Hide()
    $script:tray.ShowBalloonTip(1200, '仍在后台运行', '双击托盘图标可重新打开设置窗口。', [System.Windows.Forms.ToolTipIcon]::Info)
})

$miShow.Add_Click({
    $script:form.Show()
    $script:form.WindowState = [System.Windows.Forms.FormWindowState]::Normal
    [void]$script:form.Activate()
})

$miMute.Add_Click({
    try {
        $cur = [SSS.Audio]::IsMuted()
        [SSS.Audio]::SetMuted(-not $cur)
    } catch { }
})

$miOff.Add_Click({ [void](Set-ScreenOff) })

$miExit.Add_Click({
    $script:ReallyExit = $true
    $script:timer.Stop()
    $script:tray.Visible = $false
    $script:tray.Dispose()
    $script:form.Close()
    [System.Windows.Forms.Application]::Exit()
})

$script:tray.Add_DoubleClick({
    $script:form.Show()
    $script:form.WindowState = [System.Windows.Forms.FormWindowState]::Normal
    [void]$script:form.Activate()
})

$script:form.Add_FormClosing({
    param($sender, $e)
    if (-not $script:ReallyExit) {
        $e.Cancel = $true
        $script:form.Hide()
        $script:tray.ShowBalloonTip(1200, '仍在后台运行', '关闭窗口不会退出，右键托盘图标可退出。', [System.Windows.Forms.ToolTipIcon]::Info)
    }
})

# ============================================================
#  计时器
# ============================================================
$script:timer = New-Object System.Windows.Forms.Timer
$script:timer.Interval = 500
$script:timer.Add_Tick({
    try {
        Test-Tick
        $now = Get-Date
        if ($now.Second -eq 0) { Update-Status }
    } catch {
        Write-Log ('计时器异常: ' + $_.Exception.Message)
    }
})

# ============================================================
#  启动
# ============================================================
Write-Log '程序启动'
Invoke-StartSync
Update-Status
$script:timer.Start()

[System.Windows.Forms.Application]::Run($script:form)

Write-Log '程序退出'