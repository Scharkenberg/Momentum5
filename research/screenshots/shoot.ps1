# Screenshots of the simulator on a hidden desktop. Run only while Joe is away from the PC:
#   powershell -ExecutionPolicy Bypass -File research\screenshots\shoot.ps1 -JoeIsAway
# -BuildOnly just builds; -SkipBuild uses that build.
# Stop: double-click stop.cmd. Pause/resume: double-click pause.cmd (holds between screenshots, not during the build).
param([switch]$JoeIsAway, [switch]$JoeAgreed, [switch]$SkipBuild, [switch]$BuildOnly, [string]$Only, [string]$Pages, [string]$Text)
$ErrorActionPreference = 'Stop'
if (-not ($JoeIsAway -or $JoeAgreed -or $BuildOnly)) { Write-Host "Refusing to run: pass -JoeIsAway only when Joe has said they are away, -JoeAgreed only when Joe has agreed to this run."; exit 2 }

$Host.UI.RawUI.WindowTitle = 'M5 screenshots'
$repo = Resolve-Path (Join-Path $PSScriptRoot '..\..')
$out = Join-Path $PSScriptRoot 'out'
$app = Join-Path $out 'app'
if (Test-Path $out) { if ($SkipBuild) { Get-ChildItem $out -File | Remove-Item -Force } else { Remove-Item $out -Recurse -Force } }
New-Item -ItemType Directory -Force $app | Out-Null
Set-Content (Join-Path $out 'pid.txt') $PID

Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class M5Shots {
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct STARTUPINFO { public int cb; public string lpReserved, lpDesktop, lpTitle; public int dwX, dwY, dwXSize, dwYSize, dwXCountChars, dwYCountChars, dwFillAttribute, dwFlags; public short wShowWindow, cbReserved2; public IntPtr lpReserved2, hStdInput, hStdOutput, hStdError; }
    [StructLayout(LayoutKind.Sequential)] struct PROCESS_INFORMATION { public IntPtr hProcess, hThread; public int dwProcessId, dwThreadId; }
    [StructLayout(LayoutKind.Sequential)] struct BASIC { public long PerProcessUserTimeLimit, PerJobUserTimeLimit; public uint LimitFlags; public UIntPtr Min, Max; public uint ActiveProcessLimit; public UIntPtr Affinity; public uint PriorityClass, SchedulingClass; }
    [StructLayout(LayoutKind.Sequential)] struct IOC { public ulong r, w, o, rt, wt, ot; }
    [StructLayout(LayoutKind.Sequential)] struct EXTENDED { public BASIC Basic; public IOC Io; public UIntPtr ProcessMemory, JobMemory, PeakProcess, PeakJob; }
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr CreateDesktopW(string name, IntPtr device, IntPtr devmode, int flags, uint access, IntPtr sa);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool CreateProcessW(string app, string cmd, IntPtr pa, IntPtr ta, bool inherit, uint flags, IntPtr env, string dir, ref STARTUPINFO si, out PROCESS_INFORMATION pi);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateJobObjectW(IntPtr sa, string name);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool SetInformationJobObject(IntPtr job, int cls, ref EXTENDED info, int len);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);
    [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
    static IntPtr job, desk;
    // This process joins a kill-on-close job, so everything it starts dies with it.
    public static void Contain() {
        job = CreateJobObjectW(IntPtr.Zero, null);
        var info = new EXTENDED(); info.Basic.LimitFlags = 0x2000;
        if (!SetInformationJobObject(job, 9, ref info, Marshal.SizeOf<EXTENDED>()) || !AssignProcessToJobObject(job, GetCurrentProcess()))
            throw new Exception("job object " + Marshal.GetLastWin32Error());
    }
    // Never falls back to the visible desktop: no hidden desktop, no app.
    public static int Start(string exe) {
        desk = CreateDesktopW("M5Shots", IntPtr.Zero, IntPtr.Zero, 0, 0x10000000, IntPtr.Zero);
        if (desk == IntPtr.Zero) throw new Exception("CreateDesktop " + Marshal.GetLastWin32Error());
        var si = new STARTUPINFO { cb = Marshal.SizeOf<STARTUPINFO>(), lpDesktop = "WinSta0\\M5Shots" };
        PROCESS_INFORMATION pi;
        if (!CreateProcessW(exe, "\"" + exe + "\"", IntPtr.Zero, IntPtr.Zero, false, 0, IntPtr.Zero, System.IO.Path.GetDirectoryName(exe), ref si, out pi))
            throw new Exception("CreateProcess " + Marshal.GetLastWin32Error());
        return pi.dwProcessId;
    }
}
'@

[M5Shots]::Contain()
$parentId = (Get-CimInstance Win32_Process -Filter "ProcessId=$PID").ParentProcessId
$parent = Get-Process -Id $parentId
$deadline = (Get-Date).AddMinutes($(if ($SkipBuild) { 7 } else { 9 }))

# Exits (which kills the whole job) on stop, a vanished parent, the hard limit or a stalled step.
function Wait-Guarded($process, $log, $stallSeconds) {
    $last = Get-Date
    while (-not $process.HasExited) {
        Start-Sleep -Milliseconds 500
        if (Test-Path (Join-Path $out 'stop')) { Write-Host 'Stopped.'; exit 1 }
        if ($parent.HasExited) { Write-Host 'The starting session is gone.'; exit 1 }
        if ((Get-Date) -gt $deadline) { Write-Host 'Time limit.'; exit 1 }
        if (Test-Path (Join-Path $out 'pause')) { $last = Get-Date; continue }
        if ($log -and (Test-Path $log)) { $write = (Get-Item $log).LastWriteTime; if ($write -gt $last) { $last = $write } }
        if (((Get-Date) - $last).TotalSeconds -gt $stallSeconds) { Write-Host 'A step stalled.'; exit 1 }
    }
}

$msbuild = 'C:\Program Files\Microsoft Visual Studio\18\Insiders\MSBuild\Current\Bin\amd64\MSBuild.exe'
if (-not $SkipBuild) {
$build = Start-Process $msbuild -PassThru -WindowStyle Hidden -WorkingDirectory $repo -RedirectStandardOutput (Join-Path $out 'build.log') -ArgumentList @(
    'Momentum5.App\Momentum5.App.csproj', '-restore', '-t:Publish', '-nr:false', '-m:3', '-p:UseSharedCompilation=false', '-v:q', '-nologo',
    '-p:Configuration=Release', '-p:Platform=x64', '-p:RuntimeIdentifier=win-x64', '-p:SelfContained=true', '-p:PublishAot=false',
    '-p:WindowsPackageType=None', '-p:WindowsAppSDKSelfContained=true', '-p:WindowsAppSdkDeploymentManagerInitialize=false',
    '-p:M5Shots=true', "-p:OutDir=$out\build\", "-p:PublishDir=$app\")
$null = $build.Handle
Wait-Guarded $build $null 600
if ($build.ExitCode -ne 0) { Write-Host "Build failed, see $out\build.log"; exit 1 }
}

if ($BuildOnly) { exit 0 }
$env:M5_SHOTS = $out
$env:M5_ONLY = $Only
$env:M5_PAGES = $Pages
$env:M5_TEXT = $Text
$id = [M5Shots]::Start((Join-Path $app 'Momentum5.App.exe'))
$log = Join-Path $out 'run.log'
Wait-Guarded (Get-Process -Id $id) $log 60
if (Test-Path $log) { Get-Content $log | Select-String 'MISS|FAILED|CHECK|sound|done|stopped' }
"$((Get-ChildItem $out -Filter *.png).Count) images in $out"
