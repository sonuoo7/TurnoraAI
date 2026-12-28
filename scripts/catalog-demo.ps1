#requires -Version 7
param(
    [Parameter(Mandatory)]
    [ValidateSet('Init','Identity','Business','Gateway','Queue','Notification','Web','RegisterCustomer','Credentials')]
    [string] $Action,
    [ValidateSet('Debug','Release')]
    [string] $Configuration = 'Debug'
)
$ErrorActionPreference = 'Stop'
Set-Location (Split-Path $PSScriptRoot)
$dir = Join-Path $PWD 'secrets/catalog-demo'
$fixture = Join-Path $dir 'accounts.xml'
$public = Join-Path $dir 'public.pem'
$private = Join-Path $dir 'private.pem'
if ($Action -eq 'Init') {
    if (!(Test-Path $fixture)) {
        if (Test-Path $dir) { throw 'Demo directory already exists without an account fixture. Choose a clean demo directory before initializing.' }
        New-Item -ItemType Directory -Path $dir -Force | Out-Null
        $rsa = [Security.Cryptography.RSA]::Create(3072)
        try {
            [IO.File]::WriteAllText($private, $rsa.ExportPkcs8PrivateKeyPem())
            [IO.File]::WriteAllText($public, $rsa.ExportSubjectPublicKeyInfoPem())
        } finally { $rsa.Dispose() }
        $accounts = @{ BusinessId = [guid]::NewGuid().ToString() }
        foreach ($role in 'Owner','Customer') {
            $password = [Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes(24))
            $accounts[$role] = [pscredential]::new(($role.ToLowerInvariant() + '@demo.example.test'), (ConvertTo-SecureString $password -AsPlainText -Force))
        }
        $accounts | Export-Clixml $fixture
    }
    Write-Output 'Fixture ready. Start Identity, Business, Queue, Notification, Gateway and Web, then run RegisterCustomer.'
    return
}
if (!(Test-Path $fixture)) { throw 'Run Init first.' }
$accounts = Import-Clixml $fixture
$env:Jwt__PublicKeyPath = $public
switch ($Action) {
    'Identity' {
        $env:Jwt__PrivateKeyPath = $private
        $env:Identity__Bootstrap__0__BusinessId = $accounts.BusinessId
        $env:Identity__Bootstrap__0__Email = $accounts.Owner.UserName
        $env:Identity__Bootstrap__0__Password = $accounts.Owner.GetNetworkCredential().Password
        $env:Identity__Bootstrap__0__Role = 'Owner'
        $env:ConnectionStrings__Identity = 'Data Source=' + (Join-Path $dir 'identity.db')
        dotnet run --no-build --configuration $Configuration --project src/Services/Identity/Turnora.Identity.Api --launch-profile http
    }
    'Business' {
        $env:Business__Profiles__0__BusinessId = $accounts.BusinessId
        $env:Business__Profiles__0__DisplayName = 'Turnora Demo Studio'
        $env:ConnectionStrings__Business = 'Data Source=' + (Join-Path $dir 'business.db')
        dotnet run --no-build --configuration $Configuration --project src/Services/Business/Turnora.Business.Api --launch-profile http
    }
    'Queue' {
        $env:Queue__Counters__0__BusinessId = $accounts.BusinessId
        $env:ConnectionStrings__Queue = 'Data Source=' + (Join-Path $dir 'queue.db')
        dotnet run --no-build --configuration $Configuration --project src/Services/Queue/Turnora.Queue.Api --launch-profile http
    }
    'Notification' {
        $env:ConnectionStrings__Notification = 'Data Source=' + (Join-Path $dir 'notification.db')
        dotnet run --no-build --configuration $Configuration --project src/Services/Notification/Turnora.Notification.Api --launch-profile http
    }
    'Gateway' { dotnet run --no-build --configuration $Configuration --project src/Gateway/Turnora.Gateway --launch-profile http }
    'Web' { Set-Location src/Web/Turnora.Web; npm.cmd run dev }
    'Credentials' {
        Write-Output "Business UUID: $($accounts.BusinessId)"
        foreach ($role in 'Owner','Customer') {
            Write-Output "$role | $($accounts[$role].UserName) | $($accounts[$role].GetNetworkCredential().Password)"
        }
    }
    'RegisterCustomer' {
        $api = 'http://localhost:5000/api/v1/auth'
        function Login($account) {
            $body = @{ businessId = $accounts.BusinessId; login = $account.UserName; password = $account.GetNetworkCredential().Password }
            Invoke-RestMethod "$api/token" -Method Post -ContentType application/json -Body ($body | ConvertTo-Json)
        }
        $owner = Login $accounts.Owner
        $headers = @{ Authorization = "Bearer $($owner.accessToken)" }
        try {
            $body = @{ email = $accounts.Customer.UserName; password = $accounts.Customer.GetNetworkCredential().Password }
            Invoke-RestMethod "$api/register" -Method Post -Headers $headers -ContentType application/json -Body ($body | ConvertTo-Json) | Out-Null
        } catch {
            if ([int]$_.Exception.Response.StatusCode -ne 409) { throw }
        } finally { Invoke-RestMethod "$api/logout" -Method Post -Headers $headers | Out-Null }
        $customer = Login $accounts.Customer
        $headers = @{ Authorization = "Bearer $($customer.accessToken)" }
        try {
            $profile = Invoke-RestMethod "$api/me" -Headers $headers
            if ($profile.role -ne 'Customer' -or $profile.businessId -ne $accounts.BusinessId) { throw 'Unexpected demo membership.' }
            Write-Output "Owner and Customer verified for $($accounts.BusinessId)."
        } finally { Invoke-RestMethod "$api/logout" -Method Post -Headers $headers | Out-Null }
    }
}
