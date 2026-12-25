$samples=@($args | ForEach-Object {(Resolve-Path -LiteralPath $_).Path})
. "$PSScriptRoot\build.ps1"
& $csc @flags /target:exe /out:bin\Smoke.dll src\Core\*.cs tests\Smoke.cs
if($LASTEXITCODE){throw 'Test compilation failed'}
Copy-Item src\SkinAdapter.runtimeconfig.json bin\Smoke.runtimeconfig.json -Force
dotnet bin\Smoke.dll @samples
if($LASTEXITCODE){throw 'Tests failed'}
