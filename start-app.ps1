# Start Backend
Write-Host "Starting Backend..."
$backendProcess = Start-Process dotnet -ArgumentList "run --project Madden08.Server/Madden08.Server.csproj" -WorkingDirectory "$PSScriptRoot" -PassThru

# Start Frontend
Write-Host "Starting Frontend..."
# We use cmd /c to run npm properly on Windows
$frontendProcess = Start-Process cmd -ArgumentList "/c npm run dev" -WorkingDirectory "$PSScriptRoot\madden-08-ui" -PassThru

Write-Host "Services started."
Write-Host "Backend PID: $($backendProcess.Id)"
Write-Host "Frontend PID: $($frontendProcess.Id)"
Write-Host "Press any key to close both..."
$null = $Host.UI.RawUI.ReadKey("NoEcho,IncludeKeyDown")

Stop-Process -Id $backendProcess.Id -ErrorAction SilentlyContinue
Stop-Process -Id $frontendProcess.Id -ErrorAction SilentlyContinue
