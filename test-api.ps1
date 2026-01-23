$response = Invoke-RestMethod -Uri "http://localhost:5141/api/players/1" -Method Get
$response.attributes | ConvertTo-Json -Depth 1
