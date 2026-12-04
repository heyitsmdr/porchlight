# Regenerates the Go and C# code from proto/.
# Needs protoc and protoc-gen-go on PATH:
#   winget install Google.Protobuf
#   go install google.golang.org/protobuf/cmd/protoc-gen-go@latest

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$protoDir = Join-Path $root 'proto'
$serverDir = Join-Path $root 'server'
$goOut = Join-Path $serverDir 'internal/pb'
$csOut = Join-Path $root 'client/Assets/Porchlight/Generated'

New-Item -ItemType Directory -Force $goOut, $csOut | Out-Null

$files = @(Get-ChildItem -Path $protoDir -Recurse -Filter *.proto |
    ForEach-Object { $_.FullName.Substring($protoDir.Length + 1) -replace '\\', '/' })

Push-Location $protoDir
try {
    # module= strips the Go module path from go_package, so the file lands in server/internal/pb.
    & protoc "--go_out=$serverDir" '--go_opt=module=github.com/heyitsmdr/porchlight/server' "--csharp_out=$csOut" @files
    if ($LASTEXITCODE -ne 0) { throw "protoc failed with exit code $LASTEXITCODE" }
} finally {
    Pop-Location
}

Write-Host "Generated Go into $goOut and C# into $csOut"
