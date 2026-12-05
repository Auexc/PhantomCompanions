param(
    [string]$Game = 'E:\SteamLibrary\steamapps\common\Terraria',
    [string]$Cecil = 'E:\SteamLibrary\steamapps\common\tModLoader\Libraries\mono.cecil\0.11.6\lib\netstandard2.0\Mono.Cecil.dll'
)
$ErrorActionPreference = 'Stop'
$release = Join-Path $PSScriptRoot 'build'
$null = New-Item $release -ItemType Directory -Force
$original = Join-Path $Game 'Terraria.exe'
if (Test-Path "$original.before-phantom") { $original = "$original.before-phantom" }
if ((Get-FileHash $original).Hash -ne 'B328576BADF48C4247D2C841DBCE2C69F768D5E85491D21F72FC36C2D2D3BB01') { throw 'Unsupported Terraria build.' }
Add-Type -Path $Cecil
$resolver = [Mono.Cecil.DefaultAssemblyResolver]::new()
foreach ($dir in @($Game,$release,"$env:WINDIR\Microsoft.NET\Framework\v4.0.30319")) { $resolver.AddSearchDirectory($dir) }
foreach ($dll in Get-ChildItem "$env:WINDIR\Microsoft.NET\assembly\GAC_32\Microsoft.Xna.Framework*" -Recurse -Filter '*.dll') { $resolver.AddSearchDirectory($dll.DirectoryName) }
$parameters = [Mono.Cecil.ReaderParameters]::new()
$parameters.AssemblyResolver = $resolver
$gameModule = [Mono.Cecil.ModuleDefinition]::ReadModule($original,$parameters)
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
$references = @("/reference:$original")
foreach ($xna in Get-ChildItem "$env:WINDIR\Microsoft.NET\assembly\GAC_32\Microsoft.Xna.Framework*" -Filter '*.dll' -Recurse) {
    $references += "/reference:$($xna.FullName)"
}
foreach ($name in 'ReLogic','Ionic.Zip.CF') {
    $resource = $gameModule.Resources | Where-Object { $_.Name.EndsWith(".$name.dll") }
    $path = Join-Path $release "$name.dll"
    [IO.File]::WriteAllBytes($path, $resource.GetResourceData())
    $references += "/reference:$path"
}
foreach ($pair in @(@('Bridge','VanillaCompanionLoader'), @('Squad','PhantomCompanions'))) {
    $sources = @("$PSScriptRoot\$($pair[0]).cs")
    if ($pair[0] -eq 'Squad') { $sources += "$PSScriptRoot\Equipment.cs","$PSScriptRoot\CompanionPanel.cs" }
    & $csc /nologo /target:library /optimize+ /codepage:65001 @references "/out:$release\$($pair[1]).dll" @sources
    if ($LASTEXITCODE) { throw "Compilation failed: $($pair[0])" }
}
$loader = [Mono.Cecil.ModuleDefinition]::ReadModule("$release\VanillaCompanionLoader.dll")
$hooks = $loader.GetType('VanillaCompanionLoader.Hooks')
function Add-Hook($type, $method, $hook, $arg, $action, $arity) {
    $matchesFound = @($gameModule.GetType($type).Methods | Where-Object { $_.Name -eq $method -and ($arity -lt 0 -or $_.Parameters.Count -eq $arity) })
    if ($matchesFound.Count -ne 1) { throw "Missing or ambiguous hook: $type.$method" }
    $body = $matchesFound[0].Body
    $il = $body.GetILProcessor()
    $first = $body.Instructions[0]
    if ($arg -eq 'this') { $il.InsertBefore($first,$il.Create([Mono.Cecil.Cil.OpCodes]::Ldarg_0)) }
    if ($arg -eq 'text') { $il.InsertBefore($first,$il.Create([Mono.Cecil.Cil.OpCodes]::Ldarg_2)) }
    $target = $hooks.Methods | Where-Object Name -eq $hook
    $il.InsertBefore($first,$il.Create([Mono.Cecil.Cil.OpCodes]::Call,$gameModule.ImportReference($target)))
    if ($action -ne 'always') {
        $il.InsertBefore($first,$il.Create([Mono.Cecil.Cil.OpCodes]::Brfalse,$first))
        if ($action -eq 'true') { $il.InsertBefore($first,$il.Create([Mono.Cecil.Cil.OpCodes]::Ldc_I4_1)) }
        $il.InsertBefore($first,$il.Create([Mono.Cecil.Cil.OpCodes]::Ret))
    }
}
Add-Hook Terraria.Main UpdateWorld_Players World none always -1
Add-Hook Terraria.Main DoUpdate Menu none always -1
Add-Hook Terraria.Testing.ChatCommands.DebugCommandProcessor Process Chat text true 2
Add-Hook Terraria.Player ItemCheckWrapped ItemCheck this void -1
Add-Hook Terraria.Player GrabItems IsCompanion this void -1
Add-Hook Terraria.Player KillMe DownCompanion this void 4
$update = ($gameModule.GetType('Terraria.Player').Methods | Where-Object Name -eq 'Update').Body
$regen = @($update.Instructions | Where-Object { $_.Operand -is [Mono.Cecil.MethodReference] -and $_.Operand.FullName -eq 'System.Void Terraria.Player::UpdateLifeRegen()' })
if ($regen.Count -ne 1) { throw 'Unexpected player regeneration call site.' }
$regen[0].Operand = $gameModule.ImportReference(($hooks.Methods | Where-Object Name -eq 'LifeRegen'))
$damage = ($gameModule.GetType('Terraria.Projectile').Methods | Where-Object Name -eq 'Damage').Body
$hit = @($damage.Instructions | Where-Object { $_.Operand -is [Mono.Cecil.MethodReference] -and $_.Operand.Name -eq 'Damage_EVP' })
if ($hit.Count -ne 1 -or $hit[0].Previous.OpCode.Code -ne 'Ldloc_0') { throw 'Unexpected hostile hit call site.' }
$il = $damage.GetILProcessor()
$after = $hit[0].Next
$il.InsertBefore($after,$il.Create([Mono.Cecil.Cil.OpCodes]::Ldarg_0))
$il.InsertBefore($after,$il.Create([Mono.Cecil.Cil.OpCodes]::Ldloc_0))
$il.InsertBefore($after,$il.Create([Mono.Cecil.Cil.OpCodes]::Call,$gameModule.ImportReference(($hooks.Methods | Where-Object Name -eq 'EnemyHits'))))
# Change only the value used for ownership on the single-player branch. Keep the
# same instruction so the existing branch to it remains valid.
$ctor = $gameModule.GetType('Terraria.WorldItem').Methods | Where-Object { $_.IsConstructor -and $_.Parameters.Count -eq 1 -and $_.Parameters[0].ParameterType.FullName -eq 'Terraria.Item' }
$loads = @($ctor.Body.Instructions | Where-Object { $_.OpCode.Code -eq 'Ldsfld' -and $_.Operand.FullName -eq 'System.Int32 Terraria.Main::myPlayer' -and $_.Next.Operand.FullName -eq 'System.Int32 Terraria.WorldItem::playerIndexTheItemIsReservedFor' })
if ($loads.Count -ne 1) { throw 'Unrecognized world item ownership initialization.' }
$loads[0].OpCode = [Mono.Cecil.Cil.OpCodes]::Call
$loads[0].Operand = $gameModule.ImportReference(($hooks.Methods | Where-Object Name -eq 'PickupPlayer'))
$loop = $gameModule.GetType('Terraria.Main').Methods | Where-Object Name -eq 'UpdateWorld_Projectiles'
$calls = @($loop.Body.Instructions | Where-Object { $_.OpCode.Code -eq 'Callvirt' -and $_.Operand.FullName -eq 'System.Void Terraria.Projectile::Update(System.Int32)' })
if ($calls.Count -ne 1) { throw 'Unexpected projectile update loop.' }
$calls[0].OpCode = [Mono.Cecil.Cil.OpCodes]::Call
$calls[0].Operand = $gameModule.ImportReference(($hooks.Methods | Where-Object Name -eq 'UpdateProjectile'))
$gameModule.Write("$release\Terraria.exe")
$gameModule.Dispose()
$loader.Dispose()
Write-Output "Built for Terraria 1.4.6.2 in $release"
