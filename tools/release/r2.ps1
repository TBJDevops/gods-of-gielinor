# Sends files to Cloudflare R2 with the AWS CLI. Used by release.ps1 and assets.ps1.
# The key comes from AWS_ACCESS_KEY_ID and AWS_SECRET_ACCESS_KEY (on GitHub) or from "aws configure --profile gods" (on this PC).
$BuildBucket = 'gods-build'             # private: exported files for GitHub's builds
$DownloadBucket = 'godsofgielinor-dl'   # public at dl.godsofgielinor.com: what players download
$env:AWS_REQUEST_CHECKSUM_CALCULATION = 'when_required'; $env:AWS_RESPONSE_CHECKSUM_VALIDATION = 'when_required' # R2 doesn't know the newer ones
$env:AWS_DEFAULT_REGION = 'auto'

function Get-R2Options {
    $account = (Get-Content (Join-Path $PSScriptRoot '..\..\deploy\release.json') -Raw | ConvertFrom-Json).cloudflare_account
    if ($account -notmatch '^[0-9a-f]{32}$') { throw 'deploy\release.json: "cloudflare_account" must be the Account ID from Cloudflare (32 letters and digits)' }
    '--endpoint-url', "https://$account.r2.cloudflarestorage.com"
    if (-not $env:AWS_ACCESS_KEY_ID) { '--profile', 'gods' }
}
function Send-R2([string]$file, [string]$bucket, [string]$key, [string]$cache = 'no-cache', [string]$type = 'application/octet-stream') {
    $options = Get-R2Options
    aws s3 cp $file "s3://$bucket/$key" @options --content-type $type --cache-control $cache --only-show-errors
    if ($LASTEXITCODE -ne 0) { throw "Sending $key to $bucket failed" }
}
