param([switch]$Verify, [switch]$PrepareResourcesOnly, [switch]$Bump, [string]$BumpKind = "patch", [switch]$Package)
$ErrorActionPreference = 'Stop'
$projectRoot = $PSScriptRoot
$sourceDir = Join-Path $projectRoot 'src'
$outputDir = Join-Path $projectRoot 'bin'
New-Item -ItemType Directory -Path $outputDir -Force | Out-Null
# One version file drives the window title, about dialog, changelog and the package name.
# Semantic version: Major.Minor.Patch (e.g. 1.1.0); assembly version appends .0 as revision.
$versionFile = Join-Path $projectRoot 'version.txt'
if (-not (Test-Path -LiteralPath $versionFile)) { Set-Content -LiteralPath $versionFile -Value '1.0.0' }
$version = (Get-Content -LiteralPath $versionFile -Raw).Trim()
$vp = $version.Split('.')
if ($vp.Count -ne 3) { throw "version.txt 版本号须为 主.次.修订 三段，当前: $version" }
if ($Bump) {
    [int]$major = $vp[0]; [int]$minor = $vp[1]; [int]$patch = $vp[2]
    switch ($BumpKind) {
        "minor" { $minor++; $patch = 0 }
        "major" { $major++; $minor = 0; $patch = 0 }
        default { $patch++ }
    }
    $version = "$major.$minor.$patch"
    Set-Content -LiteralPath $versionFile -Value $version
    $vp = $version.Split('.')
}
$assemblyVersion = "$($vp[0]).$($vp[1]).$($vp[2]).0"
$versionSource = Join-Path $sourceDir 'Version.g.cs'
$versionCode = @"
namespace Toolbox
{
    internal static class AppVersion
    {
        internal const string Number = "$version";
        internal const string Assembly = "$assemblyVersion";
        internal static string Label(bool english) { return (english ? "Toolbox v" : "实用工具箱 v") + Number; }
        internal static string Label(string language) { return Label(language == "en-US"); }
    }
}
"@
[IO.File]::WriteAllText($versionSource, $versionCode, (New-Object System.Text.UTF8Encoding($false)))
Write-Host ('Version: v' + $version)
$compilerPath = Join-Path $projectRoot 'tools/roslyn/csc.exe'
$frameworkDir = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
$wpfDir = Join-Path $frameworkDir 'WPF'
$exeName = '实用工具箱-v' + $version + '.exe'
$exePath = Join-Path $outputDir $exeName
$compilerArgs = @('/nologo', '/langversion:latest', '/nullable:enable', '/nowarn:CS8618,CS8622,CS8600,CS8601,CS8602,CS8603,CS8604,CS8625,CS8632', '/target:winexe', '/platform:anycpu', '/optimize+', '/utf8output', '/codepage:65001', '/main:Toolbox.Bootstrap', ('/out:' + $exePath))
foreach ($assembly in @('PresentationFramework.dll', 'PresentationCore.dll', 'WindowsBase.dll')) { $compilerArgs += '/reference:' + (Join-Path $wpfDir $assembly) }
$compilerArgs += '/reference:' + (Join-Path $frameworkDir 'System.Xaml.dll')
$compilerArgs += '/reference:System.Xml.Linq.dll'
$compilerArgs += '/reference:System.Windows.Forms.dll'
$compilerArgs += '/reference:System.Drawing.dll'
$compilerArgs += '/reference:System.Web.Extensions.dll'
$fontPath = Join-Path $projectRoot 'assets/MiSans-Regular.ttf'
$fontResources = Join-Path $projectRoot 'work/Toolbox.g.resources'
New-Item -ItemType Directory -Path (Split-Path $fontResources) -Force | Out-Null
$writer = New-Object System.Resources.ResourceWriter($fontResources)
$fontStream = [IO.File]::OpenRead($fontPath)
try { $writer.AddResource('resources/fonts/misans-regular.ttf', $fontStream, $true); $writer.Generate() } finally { $writer.Dispose(); $fontStream.Dispose() }
$compilerArgs += '/resource:' + $fontResources + ',' + [IO.Path]::GetFileNameWithoutExtension($exePath) + '.g.resources'
$iconPath = Join-Path $projectRoot 'assets/AppIcon.ico'
$compilerArgs += '/win32icon:' + $iconPath
$compilerArgs += '/resource:' + $iconPath + ',Assets.AppIcon.ico'
foreach ($toolIcon in Get-ChildItem -LiteralPath (Join-Path $projectRoot 'assets\tools') -Filter '*.ico' -ErrorAction SilentlyContinue) { $compilerArgs += '/resource:' + $toolIcon.FullName + ',Tools.' + $toolIcon.Name }
foreach($notice in Get-ChildItem -LiteralPath (Join-Path $projectRoot 'licenses') -File){ $compilerArgs += '/resource:' + $notice.FullName + ',Licenses.' + $notice.Name }
foreach ($library in Get-ChildItem -LiteralPath (Join-Path $projectRoot 'lib') -Filter '*.dll') {
    $compilerArgs += '/reference:' + $library.FullName
    $compilerArgs += '/resource:' + $library.FullName + ',Dependencies.' + $library.Name
}
foreach ($file in @('MainWindow.xaml','Resources.xaml')) { $compilerArgs += '/resource:' + (Join-Path $sourceDir $file) + ',App.' + $file }
foreach ($page in Get-ChildItem -LiteralPath (Join-Path $sourceDir 'Pages') -Filter '*.xaml') { $compilerArgs += '/resource:' + $page.FullName + ',App.Pages.' + $page.Name }
foreach ($file in @('Bootstrap.cs','App.cs','Version.g.cs','SettingsController.cs','SettingsRendering.cs','HomePage.cs','ToolCatalog.cs','ChangelogDialog.cs','AnimatedNavigationSelectionIndicatorBehavior.cs','NotificationCenter.cs','NotificationController.cs','SelfUpdateChecker.cs','Shortcut.cs','ToastService.cs')) { $compilerArgs += Join-Path $sourceDir $file }
if ($PrepareResourcesOnly) { return }
& $compilerPath @compilerArgs
if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
Write-Host ('Built: ' + $exePath)
if ($Verify) {
    $report = Join-Path $outputDir 'verification.txt'
    if(Test-Path -LiteralPath $report){ Remove-Item -LiteralPath $report }
    $process = Start-Process -FilePath $exePath -ArgumentList '--verify' -PassThru -WindowStyle Hidden
    if (-not $process.WaitForExit(60000)) { $process.Kill(); throw 'Verification timed out.' }
    if ($process.ExitCode -ne 0) { if(Test-Path -LiteralPath $report){Get-Content -LiteralPath $report}; $startupError = Join-Path ([IO.Path]::GetTempPath()) 'Toolbox-startup-error.txt'; if(Test-Path -LiteralPath $startupError){Get-Content -LiteralPath $startupError}; throw ('Verification failed: ' + $process.ExitCode) }
    Get-Content -LiteralPath $report
}
if ($Package) {
    # Every version ships one folder split into an exe folder and a source folder.
    $packageDir = if ($env:TOOLBOX_PACKAGE_DIR) { $env:TOOLBOX_PACKAGE_DIR } else { Join-Path $projectRoot 'dist' }
    New-Item -ItemType Directory -Path $packageDir -Force | Out-Null
    $versionDir = Join-Path $packageDir ('实用工具箱-v' + $version)
    if (Test-Path -LiteralPath $versionDir) { Remove-Item -LiteralPath $versionDir -Recurse -Force }
    $exeDir = Join-Path $versionDir 'exe'
    $srcDir = Join-Path $versionDir '源码'
    New-Item -ItemType Directory -Path $exeDir -Force | Out-Null
    New-Item -ItemType Directory -Path $srcDir -Force | Out-Null

    # exe 文件夹：成品单文件，双击即用，附带使用说明。
    Copy-Item -LiteralPath $exePath -Destination (Join-Path $exeDir $exeName) -Force
    $guide = @"
实用工具箱 v$version

1. 本文件夹里只有 $exeName，双击即可运行，不需要安装。
2. 界面库、依赖与 MiSans 字体全部内嵌在 EXE 内，同目录不需要任何 DLL、配置或字体。
3. 运行需要 Windows 自带的 .NET Framework 4.8（Windows 10 1803 及以上默认自带）。
4. 设置保存在 %LOCALAPPDATA%\Toolbox\settings.xml，与 EXE 所在位置无关，换文件夹不影响已有设置。
5. 作者：Richard阿辰

版权归属：本作归属 Richard阿辰，最终解释权归作者所有，任何人不得随意修改、转发或魔改。

哔哩哔哩：https://space.bilibili.com/17479419
"@
    [IO.File]::WriteAllText((Join-Path $exeDir '使用说明.txt'), $guide, (New-Object System.Text.UTF8Encoding($true)))

    # 源码文件夹：工程源码、内嵌依赖与本地编译器，不含 bin/work/dist 构建产物。
    foreach ($folder in @('assets','lib','licenses','src','tools')) { Copy-Item -LiteralPath (Join-Path $projectRoot $folder) -Destination $srcDir -Recurse -Force }
    foreach ($file in @('Build.cmd','Build.ps1','Run.cmd','README.md','version.txt')) { Copy-Item -LiteralPath (Join-Path $projectRoot $file) -Destination $srcDir -Force }

    Write-Host ('Version folder: ' + $versionDir)
    Write-Host ('EXE folder: ' + $exeDir)
    Write-Host ('Source folder: ' + $srcDir)
}
