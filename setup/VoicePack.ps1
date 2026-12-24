param($root,$zip,$level)
$ErrorActionPreference='Stop'
$voice=Join-Path $root 'voz'
$python=& "$voice\Scripts\python.exe" -I -B -c "import sys; assert sys.version_info[:2] == (3,12); print(sys.base_prefix)"
if($LASTEXITCODE -or !$python){throw 'Se necesita el entorno de voz de Python 3.12.'}
function Add-VoiceFile($path,$name){
    [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip,$path,"voz/"+$name.Replace('\','/'),$level)
}
foreach($name in 'hablar.py','escuchar.py','COPYING'){Add-VoiceFile "$voice\$name" $name}
$catalog=Get-Content "$root\src\VoiceCatalog.cs" -Raw -Encoding UTF8
$models=[regex]::Matches($catalog,'new VoiceChoice\("([\w-]+)"')
if(!$models.Count){throw 'Falta el catálogo de voz.'}
foreach($model in $models){
    foreach($suffix in '.onnx','.onnx.json','-LICENSE.txt'){
        $name=$model.Groups[1].Value+$suffix
        Add-VoiceFile "$voice\$name" $name
    }
}
# Isolate the packaged interpreter. A venv launcher points to the build machine.
foreach($name in 'python.exe','python3.dll','python312.dll','vcruntime140.dll','vcruntime140_1.dll','LICENSE.txt'){
    Add-VoiceFile "$python\$name" "runtime/$name"
}
$writer=[IO.StreamWriter]::new($zip.CreateEntry('voz/runtime/python312._pth').Open(),[Text.UTF8Encoding]::new($false))
try{$writer.WriteLine('.');$writer.WriteLine('DLLs');$writer.WriteLine('Lib');$writer.WriteLine('..\Lib\site-packages')}
finally{$writer.Dispose()}
foreach($file in Get-ChildItem "$python\DLLs" -File){
    if($file.Name -notmatch 'test|^(tcl|tk|_tkinter)'){Add-VoiceFile $file.FullName "runtime/DLLs/$($file.Name)"}
}
foreach($file in Get-ChildItem "$python\Lib" -File -Recurse -Filter *.py){
    $rel=$file.FullName.Substring($python.Length+1)
    if($rel -notmatch '\\(site-packages|test|tests|tkinter|idlelib|ensurepip|venv|turtledemo)\\'){
        Add-VoiceFile $file.FullName "runtime/$rel"
    }
}
$packages="$voice\Lib\site-packages"
foreach($dir in Get-ChildItem $packages -Directory){
    if($dir.Name -notmatch '^(numpy(\.libs)?|onnxruntime|onnx_asr|piper_tts|flatbuffers|packaging|pathvalidate|protobuf|google)(-[\d.]+\.dist-info)?$'){continue}
    foreach($file in Get-ChildItem $dir.FullName -File -Recurse){
        $rel=$file.FullName.Substring($voice.Length+1)
        if($rel -match '\\(__pycache__|tests|test)\\|\.pyc$|\\(RECORD|direct_url\.json)$'){continue}
        Add-VoiceFile $file.FullName $rel
    }
}
