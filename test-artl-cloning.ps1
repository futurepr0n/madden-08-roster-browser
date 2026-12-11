#!/usr/bin/env pwsh
# Test script for ARTL cloning fix
# Verifies that editing a shared ARTL record clones it instead of corrupting other plays
#
# Prerequisites: Start the server first with .\start-app.ps1
# Usage: .\test-artl-cloning.ps1 [-BaseUrl http://localhost:5000] [-EntryIndex 48]

param(
    [string]$BaseUrl = "http://localhost:5000",
    [int]$EntryIndex = 48  # Bears Offensive (entry 48 = team 0 + 40 offset)
)

$api = "$BaseUrl/api/playbook"

Write-Host "=== ARTL Cloning Test ===" -ForegroundColor Cyan
Write-Host "Server: $BaseUrl"
Write-Host "Entry:  $EntryIndex"
Write-Host ""

# Step 1: Check server status
Write-Host "[1/6] Checking server status..." -ForegroundColor Yellow
try {
    $status = Invoke-RestMethod "$api/gamedata/status" -Method Get
    if (-not $status.available) {
        Write-Host "  ERROR: No GAMEDATA.dat loaded. Load one in the UI first." -ForegroundColor Red
        exit 1
    }
    Write-Host "  OK: $($status.fileName) loaded from $($status.directory)" -ForegroundColor Green
    Write-Host "  Playbooks: $($status.playbooks.Count)" -ForegroundColor Gray
} catch {
    Write-Host "  ERROR: Can't reach server at $BaseUrl. Is it running?" -ForegroundColor Red
    Write-Host "  $($_.Exception.Message)" -ForegroundColor Red
    exit 1
}

# Step 2: Load the playbook entry to get BEFORE state
Write-Host ""
Write-Host "[2/6] Loading playbook entry $EntryIndex (before edit)..." -ForegroundColor Yellow
try {
    $before = Invoke-RestMethod "$api/gamedata/entry/$EntryIndex" -Method Get
    if (-not $before.isValid) {
        Write-Host "  ERROR: Entry $EntryIndex is not valid TDB data" -ForegroundColor Red
        exit 1
    }

    $artlBefore = $before.routeArt
    $plysBefore = $before.playSlots
    $plylBefore = $before.plays

    Write-Host "  ARTL records: $($artlBefore.Count)" -ForegroundColor Green
    Write-Host "  PLYS records: $($plysBefore.Count)" -ForegroundColor Green
    Write-Host "  PLYL records: $($plylBefore.Count)" -ForegroundColor Green
} catch {
    Write-Host "  ERROR: Failed to load entry $EntryIndex" -ForegroundColor Red
    Write-Host "  $($_.Exception.Message)" -ForegroundColor Red
    exit 1
}

# Step 3: Find a shared ARTL record to test with
Write-Host ""
Write-Host "[3/6] Finding shared ARTL records..." -ForegroundColor Yellow

# Build ARTL reference map: ARTL ID -> list of (playId, slot) pairs
$artlRefs = @{}
foreach ($plys in $plysBefore) {
    $plylId = [int]$plys.PLYL
    $artlId = [int]$plys.ARTL
    $poso = [int]$plys.poso
    if ($artlId -gt 0) {
        if (-not $artlRefs.ContainsKey($artlId)) {
            $artlRefs[$artlId] = @()
        }
        $artlRefs[$artlId] += @([pscustomobject]@{ PlayId = $plylId; Slot = $poso })
    }
}

# Count unique plays per ARTL (not just slots)
$sharedArtls = @{}
foreach ($artlId in $artlRefs.Keys) {
    $uniquePlays = ($artlRefs[$artlId] | ForEach-Object { $_.PlayId } | Sort-Object -Unique).Count
    if ($uniquePlays -gt 1) {
        $sharedArtls[$artlId] = $uniquePlays
    }
}

$totalShared = $sharedArtls.Count
$totalArtl = $artlRefs.Count
Write-Host "  Shared ARTL IDs: $totalShared / $totalArtl ($([math]::Round($totalShared / [math]::Max($totalArtl,1) * 100, 1))%)" -ForegroundColor Green

if ($totalShared -eq 0) {
    Write-Host "  No shared ARTL records found in this playbook. Nothing to test." -ForegroundColor Yellow
    exit 0
}

# Pick the most-shared ARTL for maximum test impact
$testArtlId = ($sharedArtls.GetEnumerator() | Sort-Object Value -Descending | Select-Object -First 1).Key
$testShareCount = $sharedArtls[$testArtlId]
$testRefs = $artlRefs[$testArtlId]
$testPlayId = $testRefs[0].PlayId
$testSlot = $testRefs[0].Slot

# Get the play name
$playName = ($plylBefore | Where-Object { [int]$_.PLYL -eq $testPlayId } | Select-Object -First 1).name
if (-not $playName) { $playName = "Play $testPlayId" }

Write-Host "  Selected ARTL ID $testArtlId (shared by $testShareCount plays)" -ForegroundColor Cyan
Write-Host "  Will edit: Play '$playName' (ID=$testPlayId), Slot $testSlot" -ForegroundColor Cyan
Write-Host "  Other plays sharing this ARTL:" -ForegroundColor Gray
$otherRefs = $testRefs | Where-Object { $_.PlayId -ne $testPlayId } | Select-Object -First 5
foreach ($ref in $otherRefs) {
    $otherName = ($plylBefore | Where-Object { [int]$_.PLYL -eq $ref.PlayId } | Select-Object -First 1).name
    Write-Host "    - Play '$otherName' (ID=$($ref.PlayId)), Slot $($ref.Slot)" -ForegroundColor Gray
}

# Get the original ARTL data for this record
$origArtlRecord = $artlBefore | Where-Object { [int]$_.ARTL -eq $testArtlId } | Select-Object -First 1
$origAcnt = [int]$origArtlRecord.acnt
Write-Host "  Original acnt: $origAcnt" -ForegroundColor Gray

# Step 4: Make a distinctive route edit
Write-Host ""
Write-Host "[4/6] Sending route edit..." -ForegroundColor Yellow

# Create a distinctive test route (zigzag pattern) that's easy to identify
$testRoute = @(
    @{ XOffset = 10; YOffset = 50; Command = 1; ControlU = 0; ControlV = 0; ControlType = 0; CurveType = 0; LookType = 0 },
    @{ XOffset = -10; YOffset = 100; Command = 1; ControlU = 0; ControlV = 0; ControlType = 0; CurveType = 1; LookType = 0 },
    @{ XOffset = 10; YOffset = 150; Command = 0; ControlU = 0; ControlV = 0; ControlType = 0; CurveType = 0; LookType = 0 }
)

$body = @{
    entryIndex = $EntryIndex
    changes = @(
        @{
            playId = $testPlayId
            slotIndex = $testSlot
            routePoints = $testRoute
        }
    )
} | ConvertTo-Json -Depth 5

try {
    $result = Invoke-RestMethod "$api/routes" -Method Put -Body $body -ContentType "application/json"
    Write-Host "  Result: $($result.message)" -ForegroundColor Green

    if ($result.message -match "cloned (\d+)") {
        Write-Host "  ARTL CLONING CONFIRMED!" -ForegroundColor Green
    } elseif ($result.message -match "Updated") {
        Write-Host "  WARNING: No cloning reported (ARTL may not have been shared)" -ForegroundColor Yellow
    }
} catch {
    Write-Host "  ERROR: Route update failed" -ForegroundColor Red
    Write-Host "  $($_.Exception.Message)" -ForegroundColor Red
    exit 1
}

# Step 5: Reload and verify
Write-Host ""
Write-Host "[5/6] Verifying ARTL cloning..." -ForegroundColor Yellow
try {
    $after = Invoke-RestMethod "$api/gamedata/entry/$EntryIndex" -Method Get
    $artlAfter = $after.routeArt
    $plysAfter = $after.playSlots

    $artlCountDiff = $artlAfter.Count - $artlBefore.Count
    Write-Host "  ARTL records: $($artlBefore.Count) -> $($artlAfter.Count) (delta: +$artlCountDiff)" -ForegroundColor $(if ($artlCountDiff -gt 0) { "Green" } else { "Yellow" })

    # Check what ARTL ID the edited slot now points to
    $editedPlys = $plysAfter | Where-Object { [int]$_.PLYL -eq $testPlayId -and [int]$_.poso -eq $testSlot } | Select-Object -First 1
    $newArtlId = [int]$editedPlys.ARTL

    if ($newArtlId -ne $testArtlId) {
        Write-Host "  PASS: Edited slot now points to NEW ARTL ID $newArtlId (was $testArtlId)" -ForegroundColor Green
    } else {
        Write-Host "  INFO: ARTL ID unchanged ($testArtlId) - may have been edited in-place" -ForegroundColor Yellow
    }

    # Verify original ARTL is UNCHANGED (other plays should still reference it with original data)
    $origArtlAfterEdit = $artlAfter | Where-Object { [int]$_.ARTL -eq $testArtlId } | Select-Object -First 1
    if ($origArtlAfterEdit) {
        $origAcntAfter = [int]$origArtlAfterEdit.acnt
        if ($origAcntAfter -eq $origAcnt) {
            Write-Host "  PASS: Original ARTL $testArtlId UNCHANGED (acnt still $origAcnt)" -ForegroundColor Green
        } else {
            Write-Host "  FAIL: Original ARTL $testArtlId was MODIFIED! acnt: $origAcnt -> $origAcntAfter" -ForegroundColor Red
        }
    }

    # Verify the clone has our test data
    if ($newArtlId -ne $testArtlId) {
        $cloneRecord = $artlAfter | Where-Object { [int]$_.ARTL -eq $newArtlId } | Select-Object -First 1
        if ($cloneRecord) {
            $cloneAcnt = [int]$cloneRecord.acnt
            Write-Host "  Clone ARTL $newArtlId: acnt=$cloneAcnt (expected 3)" -ForegroundColor $(if ($cloneAcnt -eq 3) { "Green" } else { "Yellow" })
        }
    }

    # Verify other plays still point to original ARTL
    $otherPlaysOk = $true
    foreach ($ref in $otherRefs) {
        $otherPlysAfter = $plysAfter | Where-Object { [int]$_.PLYL -eq $ref.PlayId -and [int]$_.poso -eq $ref.Slot } | Select-Object -First 1
        if ($otherPlysAfter -and [int]$otherPlysAfter.ARTL -ne $testArtlId) {
            Write-Host "  FAIL: Play $($ref.PlayId) slot $($ref.Slot) ARTL changed from $testArtlId to $([int]$otherPlysAfter.ARTL)!" -ForegroundColor Red
            $otherPlaysOk = $false
        }
    }
    if ($otherPlaysOk) {
        Write-Host "  PASS: All other plays still reference original ARTL $testArtlId" -ForegroundColor Green
    }

} catch {
    Write-Host "  ERROR: Failed to reload entry" -ForegroundColor Red
    Write-Host "  $($_.Exception.Message)" -ForegroundColor Red
    exit 1
}

# Step 6: Summary
Write-Host ""
Write-Host "[6/6] Test Summary" -ForegroundColor Yellow
Write-Host "  Entry:       $EntryIndex" -ForegroundColor Gray
Write-Host "  Play:        '$playName' (ID=$testPlayId, Slot $testSlot)" -ForegroundColor Gray
Write-Host "  ARTL shared: $testShareCount plays" -ForegroundColor Gray
Write-Host "  Records:     $($artlBefore.Count) -> $($artlAfter.Count) (+$artlCountDiff)" -ForegroundColor Gray

if ($artlCountDiff -gt 0 -and $newArtlId -ne $testArtlId) {
    Write-Host ""
    Write-Host "  RESULT: ARTL CLONING WORKS CORRECTLY" -ForegroundColor Green
    Write-Host "  The modified GAMEDATA.dat is in the playground folder." -ForegroundColor Gray
    Write-Host "  Deploy to game: POST $api/gamedata/deploy-to-documents" -ForegroundColor Gray
} else {
    Write-Host ""
    Write-Host "  RESULT: Check output above for details" -ForegroundColor Yellow
}

Write-Host ""
Write-Host "=== Done ===" -ForegroundColor Cyan
