param(
    [string]$Name = "ben",
    [int]$Camera = 0
)

# Veri toplarken kamerayı köprü kullanamaz, önce köprüyü kapat.
Get-CimInstance Win32_Process -Filter "Name='python.exe'" |
    Where-Object { $_.CommandLine -like '*mediapipe_bridge*' } |
    ForEach-Object { Stop-Process -Id $_.ProcessId -Force }

$python = "C:\tabuvenv\Scripts\python.exe"
$script = Join-Path $PSScriptRoot "collect_data.py"
& $python $script --name $Name --camera $Camera
