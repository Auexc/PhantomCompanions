param([string]$Game = 'E:\SteamLibrary\steamapps\common\Terraria', [switch]$Uninstall)
$ErrorActionPreference = 'Stop'
$Game = (Resolve-Path -LiteralPath $Game).Path
$exe = Join-Path $Game 'Terraria.exe'
$backup = "$exe.before-phantom"
$loader = Join-Path $Game 'VanillaCompanionLoader.dll'
$folder = Join-Path $Game 'Mods\PhantomCompanions'
$plugin = Join-Path $folder 'PhantomCompanions.dll'
$manifest = Get-Content -Raw -LiteralPath "$PSScriptRoot\manifest.json" | ConvertFrom-Json
function HashFile($path) { (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash }
function RequireHash($path,$hash) {
    if (!(Test-Path -LiteralPath $path -PathType Leaf) -or (HashFile $path) -ne $hash) { throw "File verification failed: $path" }
}
function RemoveOwned($path,$hash) {
    if ((Test-Path -LiteralPath $path -PathType Leaf) -and (HashFile $path) -eq $hash) { Remove-Item -LiteralPath $path }
}
$running = Get-Process Terraria -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe }
if ($running) { throw 'Close this Terraria client before installing or uninstalling.' }
$current = HashFile $exe
$previousBuild = $manifest.previous | Where-Object { $_.patched -eq $current } | Select-Object -First 1
$upgrading = $null -ne $previousBuild
$stage = Join-Path $Game ('PhantomStage-' + [Guid]::NewGuid().ToString('N') + '.tmp')
$retired = "$stage.previous"
try {
    if ($Uninstall) {
        if ($current -eq $manifest.patched -or $upgrading) {
            RequireHash $backup $manifest.original
            [IO.File]::Replace($backup,$exe,$stage)
            RequireHash $exe $manifest.original
        } elseif ($current -eq $manifest.original) {
            RemoveOwned $backup $manifest.original
        } else {
            throw 'The game executable has changed since installation. No files were replaced.'
        }
        RemoveOwned $plugin $manifest.plugin
        foreach ($hash in $manifest.previousPlugins) { RemoveOwned $plugin $hash }
        RemoveOwned $loader $manifest.loader
        if ($upgrading) { RemoveOwned $loader $previousBuild.loader }
        Write-Output 'Vanilla executable restored. Companion removed.'
        return
    }
    if ($current -ne $manifest.original -and $current -ne $manifest.patched -and !$upgrading) { throw 'Unsupported or independently patched game executable.' }
    if ((Test-Path $backup) -or $current -ne $manifest.original) { RequireHash $backup $manifest.original }
    $payloads = @(@("$PSScriptRoot\Mods\PhantomCompanions\PhantomCompanions.dll",$plugin,$manifest.plugin),@("$PSScriptRoot\VanillaCompanionLoader.dll",$loader,$manifest.loader))
    foreach ($payload in $payloads) {
        RequireHash $payload[0] $payload[2]
        if (Test-Path -LiteralPath $payload[1]) {
            if ($upgrading -and $payload[1] -eq $loader -and (HashFile $loader) -eq $previousBuild.loader) { continue }
            if ($payload[1] -eq $plugin -and $manifest.previousPlugins -contains (HashFile $plugin)) { continue }
            RequireHash $payload[1] $payload[2]
        }
    }
    if ($current -ne $manifest.patched) {
        $sourcePath = if ($upgrading) { $backup } else { $exe }
        $source = [IO.File]::ReadAllBytes($sourcePath)
        $patch = [IO.File]::OpenRead("$PSScriptRoot\1.4.6.2.patch.gz")
        $gzip = New-Object IO.Compression.GZipStream($patch,[IO.Compression.CompressionMode]::Decompress)
        $reader = New-Object IO.BinaryReader($gzip)
        $stream = [IO.File]::Create($stage)
        try {
            while (($op = $reader.ReadByte()) -ne 69) {
                if ($op -eq 67) {
                    $at = $reader.ReadInt32()
                    $len = $reader.ReadInt32()
                    $stream.Write($source,$at,$len)
                } elseif ($op -eq 76) {
                    $len = $reader.ReadInt32()
                    $bytes = $reader.ReadBytes($len)
                    if ($bytes.Length -ne $len) { throw 'Incomplete patch data.' }
                    $stream.Write($bytes,0,$len)
                } else { throw 'Invalid patch data.' }
            }
        } finally { $stream.Dispose(); $reader.Dispose(); $gzip.Dispose(); $patch.Dispose() }
        RequireHash $stage $manifest.patched
    }
    $null = [IO.Directory]::CreateDirectory($folder)
    foreach ($payload in $payloads) {
        if ($payload[1] -eq $plugin -and (Test-Path $plugin) -and $manifest.previousPlugins -contains (HashFile $plugin)) {
            [IO.File]::Copy($payload[0],"$stage.plugin",$false)
            [IO.File]::Replace("$stage.plugin",$plugin,$retired)
            Remove-Item -LiteralPath $retired
        }
        if ($upgrading -and $payload[1] -eq $loader -and (Test-Path $loader) -and (HashFile $loader) -eq $previousBuild.loader) {
            [IO.File]::Copy($payload[0],"$stage.loader",$false)
            [IO.File]::Replace("$stage.loader",$loader,$retired)
            Remove-Item -LiteralPath $retired
        }
        if (!(Test-Path -LiteralPath $payload[1])) { [IO.File]::Copy($payload[0],$payload[1],$false) }
        RequireHash $payload[1] $payload[2]
    }
    if ($current -eq $manifest.original) {
        # File.Replace atomically switches the executable and keeps its previous contents.
        [IO.File]::Replace($stage,$exe,$backup)
    } elseif ($upgrading) {
        [IO.File]::Replace($stage,$exe,$retired)
    }
    RequireHash $exe $manifest.patched
    RequireHash $backup $manifest.original
    Write-Output "Installed PhantomCompanions for Terraria 1.4.6.2 at $Game"
} finally {
    if (Test-Path -LiteralPath $stage) { Remove-Item -LiteralPath $stage }
    if (Test-Path -LiteralPath $retired) { Remove-Item -LiteralPath $retired }
    if (Test-Path -LiteralPath "$stage.loader") { Remove-Item -LiteralPath "$stage.loader" }
    if (Test-Path -LiteralPath "$stage.plugin") { Remove-Item -LiteralPath "$stage.plugin" }
}
