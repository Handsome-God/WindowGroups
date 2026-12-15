param([switch]$Test)
$ErrorActionPreference = "Stop"
Push-Location -LiteralPath $PSScriptRoot
try {
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (!(Test-Path -LiteralPath $compiler)) { throw "csc.exe missing" }
Add-Type -AssemblyName System.Drawing
$image = [System.Drawing.Bitmap]::new(64,64)
$g = [System.Drawing.Graphics]::FromImage($image)
$g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
$shape = [System.Drawing.Drawing2D.GraphicsPath]::new()
foreach ($arc in @(@(1,1,180),@(39,1,270),@(39,39,0),@(1,39,90))) {
    $shape.AddArc($arc[0],$arc[1],24,24,$arc[2],90)
}
$shape.CloseFigure()
$brush = [System.Drawing.SolidBrush]::new([System.Drawing.Color]::FromArgb(21,95,181))
$g.FillPath($brush,$shape)
$pen = [System.Drawing.Pen]::new([System.Drawing.Color]::FromArgb(147,221,252),4)
$g.DrawRectangle($pen,13,14,29,24)
$g.FillRectangle($brush,22,23,29,25)
$g.DrawRectangle([System.Drawing.Pen]::new([System.Drawing.Color]::White,4),23,24,29,24)
$g.FillRectangle([System.Drawing.Brushes]::White,24,29,26,3)
$g.Dispose()
$icon = [System.Drawing.Icon]::FromHandle($image.GetHicon())
$file = [System.IO.File]::Create((Join-Path $PSScriptRoot 'WindowGroups.ico'))
try { $icon.Save($file) } finally { $file.Dispose(); $image.Dispose(); $brush.Dispose(); $pen.Dispose(); $shape.Dispose() }
$options = @('/nologo','/optimize+','/codepage:65001','/win32icon:WindowGroups.ico','/r:System.Windows.Forms.dll','/r:System.Drawing.dll')
$sdk = Get-ChildItem -Path (Join-Path ${env:ProgramFiles(x86)} 'Windows Kits\10\UnionMetadata\10.*\Windows.winmd') | Sort-Object FullName -Descending | Select-Object -First 1
if (!$sdk) { throw 'Windows 10/11 SDK metadata missing' }
$options += @("/r:$($sdk.FullName)",'/r:System.Runtime.WindowsRuntime.dll','/r:System.Runtime.dll','/r:System.Runtime.InteropServices.WindowsRuntime.dll','/r:System.Runtime.InteropServices.dll','/r:System.Threading.Tasks.dll','/r:System.Collections.dll')
$files = @('App.cs','Bindings.cs','Windows.cs','Groups.cs','Manager.cs','Previews.cs','SwitchView.cs','AliasDialog.cs','WindowMemory.cs','MemoryDialog.cs','ChatNames.cs','CodexTitle.cs')
& $compiler @options /t:winexe /out:..\WindowGroups.exe @files
if ($LASTEXITCODE -ne 0) { throw 'Build failed' }
if ($Test) {
    & $compiler @options /define:WINDOWGROUPS_TEST /t:exe /out:..\Checks.exe /main:WindowGroups.Checks @files Checks.cs
    if ($LASTEXITCODE -ne 0) { throw 'Checks build failed' }
    & '..\Checks.exe'
    if ($LASTEXITCODE -ne 0) { throw 'Checks failed' }
}
} finally { Pop-Location }
