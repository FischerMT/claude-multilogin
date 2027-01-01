# Sets up one shortcut, profile and taskbar icon per Claude account.
#   .\install.ps1 -Accounts Work,Personal
# The first account keeps Claude's default profile (the one signed in now).
# Safe to run again: signed-in profile folders are never touched.
param(
    [string[]]$Accounts = @('Work', 'Personal'),
    [string]$Target = "$env:USERPROFILE\ClaudeMultilogin",
    [string]$Desktop = [Environment]::GetFolderPath('Desktop')
)
$ErrorActionPreference = 'Stop'
if (-not (Get-AppxPackage Claude)) { throw 'Claude Desktop (MSIX version) is not installed.' }

# "powershell -File" passes a,b as one string
$names = @($Accounts | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim() } | Where-Object { $_ })
if ($names.Count -lt 2) { throw 'Give at least two account names, for example: -Accounts Work,Personal' }
$keys = @()
foreach ($n in $names) {
    if ($n -notmatch '^[\p{L}\p{Nd}][\p{L}\p{Nd} _-]{0,23}$') { throw "Account name '$n': use letters, digits, spaces, _ and - (24 characters at most)." }
    $k = $n.ToLowerInvariant() -replace ' ', '-'
    if ($keys -contains $k) { throw "Account name '$n' is used twice." }
    $keys += $k
}

$exe = Join-Path $Target 'ClaudeMultilogin.exe'
$null = New-Item -ItemType Directory -Force $Target
# A running copy locks its own exe
Get-Process ClaudeMultilogin -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe } | Stop-Process -Force
Start-Sleep -Milliseconds 500

$lines = for ($i = 0; $i -lt $names.Count; $i++) {
    $folder = if ($i -eq 0) { '' } else { "profiles\$($keys[$i])" }
    "$($keys[$i])`t$($names[$i])`t$folder"
    & "$PSScriptRoot\build-icon.ps1" -Label $names[$i] -OutFile "$Target\$($keys[$i]).ico" -Color $i
}
$lines | Out-File "$Target\accounts.txt" -Encoding utf8

$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
& $csc /nologo /target:winexe /optimize /codepage:65001 "/win32icon:$Target\$($keys[0]).ico" "/out:$exe" /r:System.Management.dll /r:System.Windows.Forms.dll "$PSScriptRoot\ClaudeMultilogin.cs"
if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }

$shell = New-Object -ComObject WScript.Shell
for ($i = 0; $i -lt $names.Count; $i++) {
    $lnk = Join-Path $Desktop "Claude $($names[$i]).lnk"
    $s = $shell.CreateShortcut($lnk)
    $s.TargetPath = $exe; $s.Arguments = "open $($keys[$i])"; $s.WorkingDirectory = $Target
    $s.IconLocation = "$Target\$($keys[$i]).ico,0"; $s.Save()
    # The shortcut and the windows must share this id to sit under one taskbar icon
    $p = Start-Process $exe -ArgumentList "shortcut $($keys[$i]) `"$lnk`"" -Wait -PassThru
    if ($p.ExitCode -ne 0) { throw "Could not set the id on $lnk" }
    "Created $lnk"
}
'Done. Pin the desktop shortcuts to the taskbar and open Claude with them.'
