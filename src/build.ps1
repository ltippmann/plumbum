$working_dir = "$PSScriptRoot"
$bld_dir = "$working_dir/bld"
Push-Location $working_dir

New-Item -ItemType Directory -Path $bld_dir -Force | Out-Null

docker build `
    -f "$working_dir/Plumbum/dockerfile" `
    --progress plain `
    --target publish `
    -o $bld_dir/Plumbum/publish `
    .  

Pop-Location