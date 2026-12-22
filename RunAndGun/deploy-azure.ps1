<#
Creates (once) an Azure Storage static website for Contravania, publishes the signed ClickOnce package against its URL and uploads it.
Safe to re-run: existing Azure resources are reused, and every run uploads a new version.

  .\deploy-azure.ps1                          Provision if needed, publish and upload.
  .\deploy-azure.ps1 -SkipPublish             Provision if needed and upload what is already in RunAndGun\bin\publish.
  .\deploy-azure.ps1 -TenantId <guid>         Sign in to a specific tenant (needed when the subscription requires MFA in its own tenant).
  .\deploy-azure.ps1 -Location westeurope     Region used when the storage account is first created.

The storage account name must be globally unique; it is derived from the subscription id so re-runs find the same account.
No secrets are stored: the account key is read from Azure on each run.
#>
param(
    [string]$ResourceGroup = "contravania-rg",
    [string]$Location = "centralus",
    [string]$AccountName = "",
    [string]$TenantId = "",
    [switch]$SkipPublish
)

$ErrorActionPreference = "Stop"

$az = (Get-Command az -ErrorAction SilentlyContinue).Source
if (-not $az) { $az = "C:\Program Files\Microsoft SDKs\Azure\CLI2\wbin\az.cmd" }
if (-not (Test-Path $az)) { throw "Azure CLI not found. Install it with: winget install -e --id Microsoft.AzureCLI" }

function Invoke-Az {
    $previous = $ErrorActionPreference
    $ErrorActionPreference = "Continue"
    $output = & $az @args 2>&1
    $code = $LASTEXITCODE
    $ErrorActionPreference = $previous
    if ($code -ne 0) { throw "az $($args -join ' ') failed:`n$($output -join "`n")" }
    $output | Where-Object { $_ -isnot [System.Management.Automation.ErrorRecord] }
}

function Test-Az {
    $previous = $ErrorActionPreference
    $ErrorActionPreference = "Continue"
    & $az @args 2>$null | Out-Null
    $ErrorActionPreference = $previous
    $LASTEXITCODE -eq 0
}

if (-not (Test-Az account show)) {
    if ($TenantId) { Invoke-Az login --tenant $TenantId --output none } else { Invoke-Az login --output none }
}

$subscriptionId = Invoke-Az account show --query id --output tsv
if (-not $AccountName) {
    $hash = [System.BitConverter]::ToString([System.Security.Cryptography.SHA1]::Create().ComputeHash([Text.Encoding]::UTF8.GetBytes($subscriptionId))).Replace("-", "").ToLower()
    $AccountName = "contravania" + $hash.Substring(0, 8)
}

Write-Host "Subscription $subscriptionId, storage account $AccountName"

Invoke-Az provider register --namespace Microsoft.Storage --wait --output none
Invoke-Az group create --name $ResourceGroup --location $Location --output none

if (-not (Test-Az storage account show --name $AccountName --resource-group $ResourceGroup)) {
    Write-Host "Creating storage account..."
    Invoke-Az storage account create --name $AccountName --resource-group $ResourceGroup --location $Location --sku Standard_LRS --kind StorageV2 `
        --allow-blob-public-access true --min-tls-version TLS1_2 --https-only true --output none
}

$key = Invoke-Az storage account keys list --account-name $AccountName --resource-group $ResourceGroup --query "[0].value" --output tsv
$auth = @("--account-name", $AccountName, "--account-key", $key)

Invoke-Az storage blob service-properties update @auth --static-website --index-document index.html --404-document index.html --output none
$baseUrl = (Invoke-Az storage account show --name $AccountName --resource-group $ResourceGroup --query "primaryEndpoints.web" --output tsv).Trim()
if (-not $baseUrl.EndsWith("/")) { $baseUrl += "/" }

if (-not $SkipPublish) {
    Remove-Item (Join-Path $PSScriptRoot "RunAndGun\bin\publish") -Recurse -Force -ErrorAction SilentlyContinue
    & (Join-Path $PSScriptRoot "publish.ps1") -Url $baseUrl
}

$publishDir = Join-Path $PSScriptRoot "RunAndGun\bin\publish"
if (-not (Test-Path (Join-Path $publishDir "Contravania.application"))) { throw "Nothing to upload: $publishDir\Contravania.application is missing." }

# ClickOnce needs these MIME types. Everything else (the .deploy files) is fine as octet-stream.
# The entry point is uploaded last so a client never sees a new .application before its files exist.
Write-Host "Uploading..."
Invoke-Az storage blob upload-batch @auth --destination '$web' --source $publishDir --overwrite --content-type application/octet-stream --pattern "Application Files/*" --output none
Invoke-Az storage blob upload-batch @auth --destination '$web' --source $publishDir --overwrite --content-type application/x-ms-manifest --pattern "Application Files/*.manifest" --output none
Invoke-Az storage blob upload-batch @auth --destination '$web' --source $publishDir --overwrite --content-type application/x-ms-application --pattern "*.application" --output none
Invoke-Az storage blob upload-batch @auth --destination '$web' --source $publishDir --overwrite --pattern "Launcher.exe" --output none

Write-Host ""
Write-Host "Install URL: $($baseUrl)Contravania.application"
