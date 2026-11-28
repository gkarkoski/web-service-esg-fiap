$ErrorActionPreference = 'Stop'
$path = Join-Path $PSScriptRoot '../collections/EsgTrainingManagement.postman_collection.json'
$collection = Get-Content -LiteralPath $path -Raw | ConvertFrom-Json
if ($collection.info.schema -ne 'https://schema.getpostman.com/json/collection/v2.1.0/collection.json') { throw 'Unexpected collection schema.' }
if ($collection.auth.bearer[0].value -ne '{{jwt_token}}') { throw 'Bearer variable is missing.' }
if ($collection.item.Count -ne 6) { throw 'Expected six workflow folders.' }
$requests = @($collection.item | ForEach-Object { $_.item })
if ($requests.Count -eq 0) { throw 'The collection must contain requests.' }
foreach ($item in $requests) {
    if ($item.request.url -notlike '{{base_url}}/api/*') { throw "Invalid request URL: $($item.name)" }
    if ($item.request.body) { $null = $item.request.body.raw.Replace('{{training_id}}', '1') | ConvertFrom-Json }
}
if (($collection.variable | Where-Object key -eq jwt_token).value -ne '') { throw 'The exported JWT must be empty.' }
if (($collection.variable | Where-Object key -eq employee_delete_id).value -ne '') { throw 'The exported disposable employee ID must be empty.' }
if (($collection.variable | Where-Object key -eq record_id).value -ne '') { throw 'The exported training record ID must be empty.' }
if (($collection.variable | Where-Object key -eq training_delete_id).value -ne '') { throw 'The exported disposable training ID must be empty.' }
if (($collection.variable | Where-Object key -eq requirement_delete_training_id).value -ne '') { throw 'The exported disposable requirement training ID must be empty.' }
Write-Output "Collection JSON, workflow folders, variables and $($requests.Count) requests validated. Actual Postman/Insomnia import is a separate check."
