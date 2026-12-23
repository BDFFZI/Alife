param(
    [Parameter(Mandatory)]
    [ValidatePattern('^[A-Za-z][A-Za-z0-9]*$')]
    [string]$Game
)

$ErrorActionPreference = 'Stop'
$directory = Get-Item -LiteralPath (Join-Path $PSScriptRoot "Games/$Game")
$artifacts = [IO.Path]::GetFullPath("$PSScriptRoot/../../../Outputs/TableGame/$($directory.Name)")
dotnet build "$PSScriptRoot/Alife.Function.TableGame.csproj" --artifacts-path $artifacts --output "$artifacts/bin" "-p:TableGameOnly=$($directory.Name)"
exit $LASTEXITCODE
