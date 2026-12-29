#requires -Version 7
param(
    [Parameter(Mandatory)][ValidatePattern('^[a-f0-9]{32}$')][string]$TraceId,
    [ValidateSet(16688,16686)][int]$QueryPort=16688
)
$ErrorActionPreference='Stop'
# Read only the loopback demo viewer. Do not dump raw spans, identifiers or URLs.
$result = Invoke-RestMethod "http://127.0.0.1:$QueryPort/api/v3/traces/$TraceId" -TimeoutSec 8
$nodes = @{}
foreach ($resource in $result.result.resourceSpans) {
    $service = ($resource.resource.attributes | Where-Object key -eq 'service.name').value.stringValue
    foreach ($span in $resource.scopeSpans.spans) {
        if ($span.traceId -ne $TraceId) { throw 'Mixed trace contexts' }
        foreach ($tag in $span.attributes) {
            if ($tag.key -match '^(url\.|http\.(target|url|request.header)|db.statement|db.query|user\.|customer\.|enduser\.)') {
                throw 'Private span field detected. Inspect the local redaction policy.'
            }
        }
        $nodes[$span.spanId]=[pscustomobject]@{
            service=$service
            operation=$span.name
            parent=$span.parentSpanId
            id=$span.spanId
            ms=[Math]::Round(([long]$span.endTimeUnixNano - [long]$span.startTimeUnixNano)/1e6,3)
        }
    }
}
function OneSpan($service,$name,$parent) {
    $matchesForStep=@($nodes.Values | Where-Object {
        $_.service -eq $service -and $_.operation -eq $name -and (!$parent -or $_.parent -eq $parent.id)
    })
    if ($matchesForStep.Count -ne 1) { throw "Expected one $service $name span for this parent. Wait for export and retry." }
    return $matchesForStep[0]
}
$gateway = OneSpan Gateway 'HTTP POST /api/v1/queue/dispatch' $null
$client = OneSpan Gateway 'HTTP POST' $gateway
$queue = OneSpan Queue 'HTTP POST /api/v1/queue/dispatch' $client
$publish = OneSpan Queue 'visit.publish' $queue
$consume = OneSpan Notification 'notification.consume' $publish
$store = @($nodes.Values | Where-Object { $_.service -eq 'Notification' -and $_.operation -eq 'sqlite.command' -and $_.parent -eq $consume.id })
if (!$store.Count) {throw 'Missing customer inbox database span'}
$segments = @($gateway,$client,$queue,$publish,$consume) + $store
[pscustomobject]@{
    traceId=$TraceId
    observedSpans=$nodes.Count
    selectedPath=$segments
} | ConvertTo-Json -Depth 6
