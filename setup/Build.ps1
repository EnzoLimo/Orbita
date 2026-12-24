$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot
$build=Join-Path (Split-Path $root) '.build'
$env:DOTNET_ROOT=Join-Path $build 'sdk'
$env:DOTNET_CLI_HOME=$build
$env:DOTNET_CLI_TELEMETRY_OPTOUT='1'
$env:NUGET_PACKAGES=Join-Path $build 'nuget-voz'
$env:TEMP=(New-Item -ItemType Directory -Force -Path (Join-Path $build 'temp-orbita')).FullName
$env:TMP=$env:TEMP
$output=Join-Path $build 'publish-instalador-portable'
# Ship the runtime alongside Orbita.exe so startup never extracts a bundle to %LOCALAPPDATA%.
& "$env:DOTNET_ROOT\dotnet.exe" publish "$root\src\Orbita.csproj" -c Release -o $output -p:PublishSingleFile=false -p:IncludeNativeLibrariesForSelfExtract=false -p:DebugType=None -p:DebugSymbols=false -p:RestoreLockedMode=true -v:q
if($LASTEXITCODE){throw 'Error al compilar Órbita.'}
Add-Type -AssemblyName System.IO.Compression.FileSystem
$payload=Join-Path $build 'orbita-contenido.zip'
$stream=[IO.File]::Create($payload)
try {
    $zip=[IO.Compression.ZipArchive]::new($stream,[IO.Compression.ZipArchiveMode]::Create)
    $level=[IO.Compression.CompressionLevel]::Fastest
    foreach($file in Get-ChildItem -LiteralPath $output -File -Recurse){
        $name=$file.FullName.Substring($output.Length+1).Replace('\','/')
        [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip,$file.FullName,$name,$level)
    }
    $voiceFiles=Get-ChildItem "$root\licencias\Parakeet.txt","$root\licencias\LiquidGlass.txt" -File
    foreach($name in 'config.json','vocab.txt','nemo128.onnx','encoder-model.int8.onnx','decoder_joint-model.int8.onnx'){
        $voiceFiles+=Get-Item -LiteralPath "$root\modelos\parakeet\$name"
    }
    foreach($file in $voiceFiles){
        $name=$file.FullName.Substring($root.Length+1).Replace('\','/')
        [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip,$file.FullName,$name,$level)
    }
    & "$PSScriptRoot\VoicePack.ps1" $root $zip $level
    $files=Get-ChildItem "$root\chat" -File -Recurse | Where-Object {$_.Extension -in '.cjs','.js','.mjs','.json' -or $_.Name -match '^(LICENSE|NOTICE|COPYING)'}
    foreach($file in $files){
        $name=$file.FullName.Substring($root.Length+1).Replace('\','/')
        if($name -notmatch '^chat/(dist/|node_modules/|bridge\.mjs$|LICENSE$)'){throw "Archivo inesperado $name"}
        [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip,$file.FullName,$name,$level)
    }
} finally {if($zip){$zip.Dispose()}; $stream.Dispose()}
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe /platform:x64 /optimize+ /utf8output /codepage:65001 /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll /r:System.Net.Http.dll "/win32icon:$root\src\Orbita.ico" "/resource:$payload,Orbita.zip" "/resource:$root\src\click.wav,Orbita.click.wav" "/resource:$PSScriptRoot\done.wav,Orbita.done.wav" "/out:$root\Instalar-Orbita.exe" "$PSScriptRoot\Instalar.cs" "$PSScriptRoot\SetupMotion.cs" "$root\src\Transitions.cs" "$root\src\VoiceCatalog.cs" "$root\src\OrbitaStorage.cs"
if($LASTEXITCODE){throw 'Error al empaquetar el instalador.'}
