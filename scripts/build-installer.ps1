# Gera dist\DynamicIslandSetup.exe, com o app, a ponte, o comando "island", a extensão e o .NET dentro.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$dist = Join-Path $root 'dist'
$files = Join-Path $dist 'files'
$payload = Join-Path $dist 'payload.zip'
$dotnet = Join-Path $env:ProgramFiles 'dotnet\dotnet.exe'

function Invoke-Dotnet {
    & $dotnet @args --nologo -v quiet
    if ($LASTEXITCODE -ne 0) { throw "Falhou: dotnet $args" }
}

if (Test-Path -LiteralPath $dist) { Remove-Item -LiteralPath $dist -Recurse }

# O app por último: ele traz a versão completa de arquivos que os outros têm só em parte, como WindowsBase.dll.
foreach ($name in 'Bridge', 'Cli', 'App') {
    Invoke-Dotnet publish "$root\src\DynamicIsland.$name" -c Release -r win-x64 --self-contained -o $files `
        -p:DebugType=none -p:SatelliteResourceLanguages=pt-BR
}
Copy-Item "$root\extension" "$files\extension" -Recurse

# O mesmo programa sem o pacote é o desinstalador.
$setup = "$root\src\DynamicIsland.Setup"
Invoke-Dotnet build $setup -c Release -o "$dist\uninstaller" -p:DebugType=none
Copy-Item "$dist\uninstaller\DynamicIslandSetup.exe" "$files\Uninstall.exe"

Add-Type -AssemblyName System.IO.Compression.FileSystem
[IO.Compression.ZipFile]::CreateFromDirectory($files, $payload)
Invoke-Dotnet build $setup -c Release -o "$dist\installer" -p:DebugType=none "-p:Payload=$payload"
Move-Item "$dist\installer\DynamicIslandSetup.exe" $dist
Remove-Item "$dist\uninstaller", "$dist\installer", $files, $payload -Recurse

$result = Get-Item "$dist\DynamicIslandSetup.exe"
Write-Host ("Instalador pronto: {0} ({1:0} MB)" -f $result.FullName, ($result.Length / 1MB))
