#requires -Version 7
param(
    [Parameter(Mandatory)]
    [ValidateSet('Init','Identity','Business','Gateway','Queue','Notification','Web','RegisterCustomer','Credentials')]
    [string] $Action,
    [ValidateSet('Debug','Release')]
    [string] $Configuration = 'Debug',
    [switch] $Compose
)
$ErrorActionPreference = 'Stop'
Set-Location (Split-Path $PSScriptRoot)
$dir = Join-Path $PWD 'secrets/catalog-demo'
if ($Compose) {
    if ($Action -notin 'Init','RegisterCustomer','Credentials') { throw 'Use Docker Compose to start the services.' }
    $dir = Join-Path $PWD 'secrets/compose-demo'
}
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
    if ($Compose) {
        $accounts = Import-Clixml $fixture
        $settings = Join-Path $dir '.env'
        if (!(Test-Path $settings)) {
            $values = @(
                "DEMO_BUSINESS=$($accounts.BusinessId)"
                "DEMO_OWNER=$($accounts.Owner.UserName)"
                "DEMO_PASSWORD=$($accounts.Owner.GetNetworkCredential().Password)"
                "RABBITMQ_USER=local$([guid]::NewGuid().ToString('N'))"
                "RABBITMQ_PASSWORD=$([Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(32)))"
                'RABBITMQ_PORT=35672'
                'RABBITMQ_UI_PORT=35673'
            )
            [IO.File]::WriteAllLines($settings, $values)
        }
        $certPath = Join-Path $dir 'localhost.pem'
        $keyPath = Join-Path $dir 'localhost-key.pem'
        if (!(Test-Path $certPath) -and !(Test-Path $keyPath)) {
            $tls = [Security.Cryptography.RSA]::Create(3072)
            try {
                $request = [Security.Cryptography.X509Certificates.CertificateRequest]::new(
                    'CN=localhost', $tls, [Security.Cryptography.HashAlgorithmName]::SHA256, [Security.Cryptography.RSASignaturePadding]::Pkcs1)
                $names = [Security.Cryptography.X509Certificates.SubjectAlternativeNameBuilder]::new()
                $names.AddDnsName('localhost')
                $names.AddIpAddress([Net.IPAddress]::Loopback)
                $request.CertificateExtensions.Add($names.Build())
                $now = [DateTimeOffset]::UtcNow
                $certificate = $request.CreateSelfSigned($now.AddMinutes(-5), $now.AddDays(45))
                [IO.File]::WriteAllText($keyPath, $tls.ExportPkcs8PrivateKeyPem())
                [IO.File]::WriteAllText($certPath, $certificate.ExportCertificatePem())
            } finally { $tls.Dispose() }
        }
        if (!(Test-Path $certPath) -or !(Test-Path $keyPath)) { throw 'Incomplete local HTTPS key pair.' }
        Write-Output 'Isolated Compose fixture ready. Start Compose before RegisterCustomer.'
        return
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
        $api = if ($Compose) { 'https://localhost:18080/api/v1/auth' } else { 'http://localhost:5000/api/v1/auth' }
        $handler = [Net.Http.SocketsHttpHandler]::new()
        $handler.AllowAutoRedirect = $false
        $handler.UseCookies = $false
        $handler.UseProxy = $false
        if ($Compose) {
            # Scope local certificate trust to this client. Keep hostname and expiry checks.
            $policy = [Security.Cryptography.X509Certificates.X509ChainPolicy]::new()
            $policy.TrustMode = 'CustomRootTrust'
            $policy.RevocationMode = 'NoCheck'
            [void]$policy.CustomTrustStore.Add([Security.Cryptography.X509Certificates.X509Certificate2]::CreateFromPem(
                [IO.File]::ReadAllText((Join-Path $dir 'localhost.pem'))))
            $handler.SslOptions.CertificateChainPolicy = $policy
        }
        $client = [Net.Http.HttpClient]::new($handler)
        function Invoke-DemoApi($path, $payload, $auth, [switch] $AllowConflict) {
            $method = if ($path -eq 'me') { 'GET' } else { 'POST' }
            $message = [Net.Http.HttpRequestMessage]::new($method, "$api/$path")
            $result = $null
            try {
                if ($auth) { $message.Headers.Add('Authorization', $auth.Authorization) }
                if ($payload) {
                    $message.Content = [Net.Http.StringContent]::new(($payload | ConvertTo-Json), [Text.Encoding]::UTF8, 'application/json')
                }
                $result = $client.SendAsync($message).GetAwaiter().GetResult()
                if ($AllowConflict -and [int]$result.StatusCode -eq 409) { return }
                [void]$result.EnsureSuccessStatusCode()
                $text = $result.Content.ReadAsStringAsync().GetAwaiter().GetResult()
                if ($text) { $text | ConvertFrom-Json }
            } finally {
                if ($result) { $result.Dispose() }
                $message.Dispose()
            }
        }
        function Login($account) {
            $body = @{ businessId = $accounts.BusinessId; login = $account.UserName; password = $account.GetNetworkCredential().Password }
            Invoke-DemoApi token $body
        }
        try {
            $owner = Login $accounts.Owner
            $headers = @{ Authorization = "Bearer $($owner.accessToken)" }
            try {
                $body = @{ email = $accounts.Customer.UserName; password = $accounts.Customer.GetNetworkCredential().Password }
                Invoke-DemoApi register $body $headers -AllowConflict | Out-Null
            } finally { Invoke-DemoApi logout $null $headers | Out-Null }
            $customer = Login $accounts.Customer
            $headers = @{ Authorization = "Bearer $($customer.accessToken)" }
            try {
                $profile = Invoke-DemoApi me $null $headers
                if ($profile.role -ne 'Customer' -or $profile.businessId -ne $accounts.BusinessId) { throw 'Unexpected demo membership.' }
                Write-Output "Owner and Customer verified for $($accounts.BusinessId)."
            } finally { Invoke-DemoApi logout $null $headers | Out-Null }
        } finally { $client.Dispose() }
    }
}
