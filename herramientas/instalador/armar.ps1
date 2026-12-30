# Arma instalador\InstalarBridge.exe. Necesita el SDK de .NET 10 y la carpeta de scrcpy en publicado\scrcpy.
param([string]$Salida = (Join-Path (Get-Location) 'instalador'), [string]$Scrcpy = (Join-Path (Get-Location) 'publicado\scrcpy'))
$ErrorActionPreference = 'Stop'
$aca = $PSScriptRoot
$raiz = Split-Path (Split-Path $aca)
$csc = "$env:windir\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$trabajo = Join-Path ([IO.Path]::GetTempPath()) ('bridge-' + [guid]::NewGuid().ToString('N').Substring(0, 8))
if (-not (Test-Path "$Scrcpy\scrcpy.exe")) { throw "No está scrcpy en $Scrcpy" }
New-Item -ItemType Directory -Force "$trabajo\app", $Salida | Out-Null

# Sin símbolos: guardan la ruta de la carpeta de quien compila
dotnet publish "$raiz\src\PuenteMoto.App" -c Release -r win-x64 --self-contained -p:DebugType=none -p:DebugSymbols=false -o "$trabajo\app" | Where-Object { $_ -match 'error' }
if ($LASTEXITCODE) { throw 'No compiló' }
Copy-Item $Scrcpy "$trabajo\app\scrcpy" -Recurse

$comun = '/nologo', '/target:winexe', '/platform:anycpu', '/optimize+', "/win32manifest:$aca\instalador.manifest", "/win32icon:$raiz\src\PuenteMoto.App\PuenteMoto.ico",
    '/r:System.IO.Compression.dll', '/r:System.IO.Compression.FileSystem.dll', '/r:System.Windows.Forms.dll', '/r:System.Drawing.dll'
& $csc @comun "/out:$trabajo\app\Desinstalar.exe" "$aca\Instalador.cs"
if ($LASTEXITCODE) { throw 'No compiló el desinstalador' }
Add-Type -AssemblyName System.IO.Compression.FileSystem
[IO.Compression.ZipFile]::CreateFromDirectory("$trabajo\app", "$trabajo\app.zip")
& $csc @comun "/resource:$trabajo\app.zip,app.zip" "/out:$Salida\InstalarBridge.exe" "$aca\Instalador.cs"
if ($LASTEXITCODE) { throw 'No compiló el instalador' }
Remove-Item $trabajo -Recurse -Force
Get-Item "$Salida\InstalarBridge.exe" | ForEach-Object { "$($_.FullName): $([math]::Round($_.Length / 1MB, 1)) MB" }
