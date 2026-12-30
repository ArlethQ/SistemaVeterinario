# Instala Three.js localmente, fijado a una versión reproducible. Requiere red y npm.
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$dst = Join-Path $root 'wwwroot/lib/numi/three'
$temp = Join-Path ([IO.Path]::GetTempPath()) ('numi-three-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $temp | Out-Null
npm pack three@0.170.0 --pack-destination $temp
if ($LASTEXITCODE -ne 0) { throw 'No se pudo descargar Three.js. La mascota local seguirá funcionando.' }
tar -xf (Join-Path $temp 'three-0.170.0.tgz') -C $temp
if ($LASTEXITCODE -ne 0) { throw 'No se pudo extraer Three.js.' }
$source = Join-Path $temp 'package'
New-Item -ItemType Directory -Force -Path (Join-Path $dst 'build'),(Join-Path $dst 'examples/jsm/loaders'),(Join-Path $dst 'examples/jsm/utils') | Out-Null
Copy-Item (Join-Path $source 'build/three.module.js') (Join-Path $dst 'build/three.module.js') -Force
$core = Join-Path $source 'build/three.core.js'
if (Test-Path $core) { Copy-Item $core (Join-Path $dst 'build/three.core.js') -Force }
Copy-Item (Join-Path $source 'LICENSE') (Join-Path $dst 'LICENSE') -Force
foreach ($dir in 'loaders','utils') {
    Get-ChildItem (Join-Path $source "examples/jsm/$dir") -File -Filter '*.js' |
      Where-Object { $_.Name -in @('GLTFLoader.js','BufferGeometryUtils.js','TextureUtils.js','SkeletonUtils.js') } |
      ForEach-Object {
        $content=[IO.File]::ReadAllText($_.FullName)
        $content=$content.Replace("from 'three'","from '../../../build/three.module.js'").Replace('from "three"','from "../../../build/three.module.js"')
        [IO.File]::WriteAllText((Join-Path $dst "examples/jsm/$dir/$($_.Name)"),$content,(New-Object Text.UTF8Encoding($false)))
      }
}
Write-Host "Three.js instalado en $dst. Reinicia y recompila la aplicación."
