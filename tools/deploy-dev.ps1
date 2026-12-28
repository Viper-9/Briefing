# 개발용 배포: 빌드한 DLL 과 번들을 SPT 플러그인 폴더에 복사한다. 게임이 켜져 있으면 DLL 이 잠겨 실패한다.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
[xml]$props = Get-Content (Join-Path $root 'Briefing.local.props')
$spt = $props.Project.PropertyGroup.SptRoot
$dest = Join-Path $spt 'BepInEx\plugins\Briefing'
New-Item -ItemType Directory -Force $dest | Out-Null

dotnet build (Join-Path $root 'client\Briefing.Client\Briefing.Client.csproj') -c Release
if ($LASTEXITCODE -ne 0) { throw 'build failed' }
$bin = Join-Path $root 'client\Briefing.Client\bin\Release\net10.0'
foreach ($dll in 'Briefing.Client.dll', 'Briefing.Core.dll') { Copy-Item (Join-Path $bin $dll) $dest -Force }

# 번들 앞머리에 만든 에디터 버전이 적혀 있다. Unity 6 이 아닌 번들은 5.0 에서 깨질 수 있어 넣지 않는다.
$bundle = Join-Path $root 'unity\Build\briefing.bundle'
$old = Join-Path $dest 'briefing.bundle'
$head = if (Test-Path $bundle) { [System.Text.Encoding]::ASCII.GetString([System.IO.File]::ReadAllBytes($bundle)[0..63]) } else { '' }
if ($head -match '6000\.') { Copy-Item $bundle $dest -Force }
else {
    if (Test-Path $old) { Remove-Item $old }
    Write-Host 'briefing.bundle not deployed (missing or not built with Unity 6)'
}
Write-Host "deployed to $dest"
