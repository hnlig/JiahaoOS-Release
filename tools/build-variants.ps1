param([string]$OutDir = (Join-Path $PSScriptRoot '..\release-artifacts'))
$ErrorActionPreference = 'Stop'
$root = Resolve-Path (Join-Path $PSScriptRoot '..')
$out = [System.IO.Path]::GetFullPath($OutDir)
New-Item -ItemType Directory -Path $out -Force | Out-Null
$variants = @(
  @{ V = 'CoreVideo';     Ver = '1.0.0'; Name = 'JiahaoOS-1.0.0-core-video' },
  @{ V = 'CoreCode';      Ver = '1.0.1'; Name = 'JiahaoOS-1.0.1-core-code' },
  @{ V = 'PalmBootVideo'; Ver = '2.0.0'; Name = 'JiahaoOS-2.0.0-palm-boot-video' },
  @{ V = 'PalmBootCode';  Ver = '2.0.1'; Name = 'JiahaoOS-2.0.1-palm-boot-code' },
  @{ V = 'PalmLogoVideo'; Ver = '2.1.0'; Name = 'JiahaoOS-2.1.0-palm-logo-video' },
  @{ V = 'PalmLogoCode';  Ver = '2.1.1'; Name = 'JiahaoOS-2.1.1-palm-logo-code' }
)
$sw = [System.Diagnostics.Stopwatch]::StartNew()
foreach ($v in $variants) {
  $publish = Join-Path $out ("build\" + $v.V)
  if (Test-Path $publish) { Remove-Item -Recurse -Force $publish }
  Push-Location $root
  try {
    dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=false -p:DebugType=none -p:Variant=$($v.V) -p:Version=$($v.Ver) -o $publish -v q -nologo | Out-Host
  } finally { Pop-Location }
  $exe = Join-Path $publish 'JiaohaoOS.exe'
  if (-not (Test-Path $exe)) { throw "missing exe for $($v.V)" }
  $dest = Join-Path $out ($v.Name + '-win-x64.exe')
  Copy-Item $exe $dest -Force
  $size = (Get-Item $dest).Length
  Write-Output ("BUILT {0} ver={1} variant={2} bytes={3} elapsed={4:F0}s" -f $v.Name, $v.Ver, $v.V, $size, $sw.Elapsed.TotalSeconds)
}
Write-Output ("ALL DONE in {0:F0}s -> {1}" -f $sw.Elapsed.TotalSeconds, $out)
