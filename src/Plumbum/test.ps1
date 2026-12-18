[CmdletBinding()]
param(
    [switch]$UseLocalReferences
)

$working_dir = "$PSScriptRoot/.."
$bld_dir = "$working_dir/bld"
Push-Location $working_dir

New-Item -ItemType Directory -Path $bld_dir -Force | Out-Null

$unittests_iid_path = "$bld_dir/plumbum.unittests.iid"

docker build `
    -f ./Plumbum/dockerfile `
    --iidfile $unittests_iid_path `
    --progress plain `
    --target test `
    .  

docker run -t `
    -v ./bld/Plumbum/TestResults:/src/TestResults `
    (Get-Content $unittests_iid_path) `

Pop-Location