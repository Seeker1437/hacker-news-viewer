<#
.SYNOPSIS
    Creates the Azure Web App for this repository and lets its GitHub Actions workflow deploy to it.

.DESCRIPTION
    Run once, signed in to both CLIs ("az login" and "gh auth login"). It creates a resource group,
    a Free (F1) Linux plan and a .NET 10 Web App, then an Entra application that GitHub Actions
    signs in as through OpenID Connect, so no password or publish profile is stored anywhere.
    The last step writes the three ids and the app name to the repository, which switches the
    deploy job in .github/workflows/ci.yml on.

    A Web App that already exists, made in the portal for example, is kept and only configured.
    Pass its name and its resource group.

    It is safe to run again. If Azure answers that the Free plan has no quota in a region, run
    it again with another -Location. The resource group stays where it was first created.

.EXAMPLE
    ./deploy/azure-setup.ps1 -AppName hn-viewer-demo -Repository octocat/hacker-news-viewer
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string] $AppName,
    [Parameter(Mandatory)] [string] $Repository,
    [string] $ResourceGroup = "$AppName-rg",
    [string] $Location = 'eastus',
    [string] $Sku = 'F1'
)

$ErrorActionPreference = 'Stop'

function Invoke-Cli {
    param([Parameter(Mandatory)] [string] $Command, [Parameter(ValueFromRemainingArguments)] [string[]] $Arguments)
    $output = & $Command @Arguments
    if ($LASTEXITCODE -ne 0) { throw "$Command $($Arguments -join ' ') failed." }
    $output
}

$account = Invoke-Cli az account show --output json | ConvertFrom-Json

if ((Invoke-Cli az group exists --name $ResourceGroup) -ne 'true') {
    Invoke-Cli az group create --name $ResourceGroup --location $Location --output none
}

$existing = Invoke-Cli az webapp list --resource-group $ResourceGroup --query "[?name=='$AppName'].name" --output tsv
if ($existing) {
    # The runtime name has a "|" in it, which the Windows command shell behind az would read
    # as a pipe. A file keeps it out of the command line.
    $runtime = Join-Path ([IO.Path]::GetTempPath()) "$AppName-runtime.json"
    Set-Content -Path $runtime -Value '{ "linuxFxVersion": "DOTNETCORE|10.0" }' -Encoding ascii
    try {
        Invoke-Cli az webapp config set --name $AppName --resource-group $ResourceGroup --generic-configurations "@$runtime" --output none
    }
    finally {
        Remove-Item $runtime -ErrorAction SilentlyContinue
    }
    Invoke-Cli az webapp update --name $AppName --resource-group $ResourceGroup --https-only true --output none
}
else {
    Invoke-Cli az appservice plan create --name "$AppName-plan" --resource-group $ResourceGroup --location $Location --is-linux --sku $Sku --output none
    Invoke-Cli az webapp create --name $AppName --resource-group $ResourceGroup --plan "$AppName-plan" --runtime 'DOTNETCORE:10.0' --https-only true --output none
}

# App Service ends TLS before the app. This makes the app read the original scheme from the
# platform's X-Forwarded-Proto header, so it sends its HSTS header.
Invoke-Cli az webapp config appsettings set --name $AppName --resource-group $ResourceGroup --settings ASPNETCORE_FORWARDEDHEADERS_ENABLED=true --output none

if ($Sku -ne 'F1' -and $Sku -ne 'D1') {
    Invoke-Cli az webapp config set --name $AppName --resource-group $ResourceGroup --always-on true --output none
}

$application = Invoke-Cli az ad app create --display-name "$AppName-github-deploy" --output json | ConvertFrom-Json

# An application of this name that was here before must be one this script made: it signs in
# only through GitHub, so it never has a password or a certificate.
if (@($application.passwordCredentials).Count + @($application.keyCredentials).Count -gt 0) {
    throw "The application '$($application.displayName)' has a password or certificate. Remove it, or use another -AppName."
}
$principal = Invoke-Cli az ad sp list --filter "appId eq '$($application.appId)'" --output json | ConvertFrom-Json | Select-Object -First 1
if (-not $principal) {
    $principal = Invoke-Cli az ad sp create --id $application.appId --output json | ConvertFrom-Json
}

$scope = "/subscriptions/$($account.id)/resourceGroups/$ResourceGroup/providers/Microsoft.Web/sites/$AppName"
Invoke-Cli az role assignment create --role 'Website Contributor' --assignee-object-id $principal.id --assignee-principal-type ServicePrincipal --scope $scope --output none

# GitHub decides how a repository names itself when it signs in. Newer repositories add
# their numeric ids, so the name is asked for here and not built from -Repository.
$subject = Invoke-Cli gh api "repos/$Repository/actions/oidc/customization/sub" --jq '.sub_claim_prefix // empty'
if (-not $subject) { $subject = "repo:$Repository" }

$credential = Join-Path ([IO.Path]::GetTempPath()) "$AppName-federated-credential.json"
@{
    name      = 'github-main'
    issuer    = 'https://token.actions.githubusercontent.com'
    subject   = "${subject}:ref:refs/heads/main"
    audiences = @('api://AzureADTokenExchange')
} | ConvertTo-Json | Set-Content -Path $credential -Encoding utf8
try {
    $federated = Invoke-Cli az ad app federated-credential list --id $application.id --query "[?name=='github-main'].name" --output tsv
    if ($federated) {
        # Rewritten each time, so a run for another repository does not leave the old one trusted.
        Invoke-Cli az ad app federated-credential update --id $application.id --federated-credential-id github-main --parameters $credential --output none
    }
    else {
        Invoke-Cli az ad app federated-credential create --id $application.id --parameters $credential --output none
    }
}
finally {
    Remove-Item $credential -ErrorAction SilentlyContinue
}

Invoke-Cli gh secret set AZURE_CLIENT_ID --repo $Repository --body $application.appId
Invoke-Cli gh secret set AZURE_TENANT_ID --repo $Repository --body $account.tenantId
Invoke-Cli gh secret set AZURE_SUBSCRIPTION_ID --repo $Repository --body $account.id
Invoke-Cli gh variable set AZURE_WEBAPP_NAME --repo $Repository --body $AppName

$hostName = Invoke-Cli az webapp show --name $AppName --resource-group $ResourceGroup --query defaultHostName --output tsv
"Ready. The next push to main deploys to https://$hostName"
