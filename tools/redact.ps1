<#
.SYNOPSIS
  Redacts Azure environment identifiers from text before it is pasted into docs, issues, or commits.

.DESCRIPTION
  Replaces GUIDs (subscription/tenant/object IDs), ARM resource ID prefixes, Azure AI endpoint host names,
  email addresses, and bearer tokens. Pass -Literal for any other names (resource group, account) that must
  not leave your machine. Well-known public GUIDs (built-in role definition IDs, the zero GUID) are kept.

.EXAMPLE
  az cognitiveservices account deployment list -g $rg -n $acct -o json | ./tools/redact.ps1 -Literal $rg, $acct

.EXAMPLE
  ./tools/redact.ps1 -Path spike-output.txt -Literal $rg, $acct > spike-output.redacted.txt
#>
[CmdletBinding()]
param(
    [Parameter(ValueFromPipeline = $true)]
    [string[]] $InputObject,

    [string] $Path,

    # Additional literal strings (resource group, account names, ...) to replace with <redacted>.
    [string[]] $Literal = @()
)

begin {
    $lines = [System.Collections.Generic.List[string]]::new()

    # Public, well-known GUIDs that are safe to keep (built-in Azure role definition IDs, zero GUID).
    $allowedGuids = @(
        '00000000-0000-0000-0000-000000000000',
        '53ca6127-db72-4b80-b1b0-d745d6d5456d', # Foundry User
        'a97b65f3-24c7-4388-baec-2e87135dc908', # Cognitive Services User
        '5e0bd9bd-7b93-4f28-af87-19fc36ad61bd'  # Cognitive Services OpenAI User
    )
}

process {
    foreach ($line in $InputObject) { $lines.Add($line) }
}

end {
    $text = if ($Path) { Get-Content -Raw -LiteralPath $Path } else { $lines -join [Environment]::NewLine }

    foreach ($value in $Literal | Where-Object { $_ }) {
        $text = $text -replace [regex]::Escape($value), '<redacted>'
    }

    $text = [regex]::Replace($text, '(?i)\b[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}\b', {
        param($m)
        if ($allowedGuids -contains $m.Value.ToLowerInvariant()) { $m.Value } else { '<guid>' }
    })
    $text = $text -replace '(?i)(/subscriptions/)[^/\s"'']+', '$1<subscription>'
    $text = $text -replace '(?i)(/resourceGroups/)[^/\s"'']+', '$1<resource-group>'
    $text = $text -replace '(?i)(/accounts/)[^/\s"'']+', '$1<account>'
    $text = $text -replace '(?i)\b[a-z0-9-]+\.(services\.ai|openai|cognitiveservices)\.azure\.com', '<account>.$1.azure.com'
    $text = $text -replace '(?i)\b[A-Z0-9._%+-]+@[A-Z0-9.-]+\.[A-Z]{2,}\b', '<email>'
    $text = $text -replace '(?i)(bearer\s+)[A-Za-z0-9._~+/=-]+', '$1<token>'
    $text = $text -replace '\beyJ[A-Za-z0-9_-]{10,}\.[A-Za-z0-9_-]{10,}\.[A-Za-z0-9_-]*', '<jwt>'

    $text
}
