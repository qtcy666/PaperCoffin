param([ValidateSet('inspect','preview','train')][string]$Command = 'preview', [switch]$Show)
$python = Join-Path $PSScriptRoot '.venv\Scripts\python.exe'
$script = Join-Path $PSScriptRoot 'fear_model.py'
if (-not (Test-Path -LiteralPath $python)) { throw 'Create .venv and install requirements.txt first.' }
if ($Show) { & $python $script $Command --show }
else { & $python $script $Command }
exit $LASTEXITCODE
