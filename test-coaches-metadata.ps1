$response = Invoke-RestMethod -Uri "http://localhost:5141/api/coaches/metadata" -Method Get
$response | ConvertTo-Json -Depth 1
