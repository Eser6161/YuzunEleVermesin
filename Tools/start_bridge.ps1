param(
    [switch]$Preview,
    [int]$Camera = 0,
    [int]$Port = 52100
)

# Kısa yoldaki sanal ortamı kullanır (README'de anlatıldığı gibi C:\tabuvenv).
$python = "C:\tabuvenv\Scripts\python.exe"
if (-not (Test-Path $python)) {
    Write-Error "C:\tabuvenv yok. README'deki 'Sanal ortamı kısa bir yola kur' adımını yap."
    exit 1
}

$script = Join-Path $PSScriptRoot "mediapipe_bridge.py"
$args = @($script, "--camera", $Camera, "--port", $Port)
if ($Preview) { $args += "--preview" }
& $python @args
