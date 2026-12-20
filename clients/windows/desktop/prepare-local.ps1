param(
    [string]$Destination = "$PSScriptRoot\build\LocalAI",
    [string]$Cache = "$PSScriptRoot\build\downloads"
)
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
New-Item -ItemType Directory -Force -Path $Destination,$Cache | Out-Null

function Get-CheckedAsset([string]$Url, [string]$Name, [string]$Hash) {
    $path = Join-Path $Cache $Name
    if (Test-Path -LiteralPath $path) {
        if ((Get-FileHash -LiteralPath $path).Hash -eq $Hash) { return $path }
        $path = Join-Path $Cache (([Guid]::NewGuid().ToString('N')) + '-' + $Name)
    }
    Write-Host "Downloading $Name"
    & curl.exe --fail --location --show-error --retry 3 --connect-timeout 20 --output $path $Url
    if ($LASTEXITCODE -or (Get-FileHash -LiteralPath $path).Hash -ne $Hash) { throw "Download or checksum failed: $Name" }
    return $path
}

$base = 'https://huggingface.co/Qwen/Qwen3-VL-2B-Instruct-GGUF/resolve/52d6c8ffea26cc873ac5ad116f8631268d7eb503'
$llama = 'https://github.com/ggml-org/llama.cpp/releases/download/b13547'
$archive = Get-CheckedAsset "$llama/llama-b13547-bin-win-vulkan-x64.zip" 'llama-b13547-bin-win-vulkan-x64.zip' 'da9f7287425d513bf163f0851edd627f0e7b9b2c0d524a56143236a31a6a47e8'
$bin = Join-Path $Cache ('runtime-' + [Guid]::NewGuid().ToString('N'))
Expand-Archive -LiteralPath $archive -DestinationPath $bin
$files = @('llama-server.exe','llama-server-impl.dll','llama-common.dll','llama.dll','mtmd.dll','ggml.dll','ggml-base.dll','ggml-vulkan.dll','libomp.dll','LICENSE-LLVM-OpenMP')
foreach ($name in $files) { Copy-Item -LiteralPath (Join-Path $bin $name) -Destination $Destination -Force }
Get-ChildItem -LiteralPath $bin -File -Filter 'ggml-cpu-*.dll' | Copy-Item -Destination $Destination -Force
$assets = @(
    @("$base/Qwen3VL-2B-Instruct-Q4_K_M.gguf",'Qwen3VL-2B-Instruct-Q4_K_M.gguf','089d75c52f4b7ffc56ba998ffc50aae89fcafc755f9e7208aacca281dca6c2ae'),
    @("$base/mmproj-Qwen3VL-2B-Instruct-Q8_0.gguf",'mmproj-Qwen3VL-2B-Instruct-Q8_0.gguf','f9a68fabba69c3b81e153367b2c7521030b0fa8bb0de400c9599c8e6725f9c82'),
    @('https://www.apache.org/licenses/LICENSE-2.0.txt','Qwen3-VL-APACHE-2.0.txt','cfc7749b96f63bd31c3c42b5c471bf756814053e847c10f3eb003417bc523d30'),
    @('https://raw.githubusercontent.com/ggml-org/llama.cpp/b13547/LICENSE','llama-cpp-LICENSE.txt','94f29bbed6a22c35b992c5c6ebf0e7c92f13b836b90f36f461c9cf2f0f1d010d')
)
foreach ($item in $assets) {
    $path = Get-CheckedAsset $item[0] $item[1] $item[2]
    Copy-Item -LiteralPath $path -Destination (Join-Path $Destination $item[1]) -Force
}
Write-Host "Local model ready: $Destination"
