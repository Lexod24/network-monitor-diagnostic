param([string]$Root)

@(
    'src\Tests\SelfTests.Authentication.cs'
    'src\Tests\SelfTests.Controls.cs'
    'src\Tests\SelfTests.Diagnostics.cs'
    'src\Tests\SelfTests.GameBooster.cs'
    'src\Tests\SelfTests.cs'
) | ForEach-Object { Join-Path $Root $_ }
