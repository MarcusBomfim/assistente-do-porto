# Baixa o modelo de embeddings multilingual-e5-small (licença MIT) do Hugging Face
# para a pasta modelos/, fora do git (ADR-0012).
#
# A versão é fixa (um commit do repositório do modelo) e cada arquivo é
# conferido pelo SHA-256: um modelo é código que roda na sua máquina, e o que
# você baixa tem de ser exatamente o que foi testado.
#
#   powershell -ExecutionPolicy Bypass -File ferramentas/baixar-modelo.ps1

param(
    # Join-Path de um em um: funciona no PowerShell 5.1 do Windows e no pwsh do Linux (CI).
    [string] $Destino = (Join-Path (Join-Path (Join-Path $PSScriptRoot '..') 'modelos') 'multilingual-e5-small')
)

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'

$commit = '614241f622f53c4eeff9890bdc4f31cfecc418b3'
$base = "https://huggingface.co/intfloat/multilingual-e5-small/resolve/$commit/onnx"

$arquivos = [ordered]@{
    'model.onnx'              = 'ca456c06b3a9505ddfd9131408916dd79290368331e7d76bb621f1cba6bc8665'
    'sentencepiece.bpe.model' = 'cfc8146abe2a0488e9e2a0c56de7952f7c11ab059eca145a0a727afce0db2865'
}

New-Item -ItemType Directory -Force $Destino | Out-Null

foreach ($nome in $arquivos.Keys) {
    $caminho = Join-Path $Destino $nome
    $esperado = $arquivos[$nome]

    if ((Test-Path $caminho) -and (Get-FileHash $caminho -Algorithm SHA256).Hash -eq $esperado) {
        Write-Host "$nome já está aqui e confere."
        continue
    }

    Write-Host "Baixando $nome..."
    $temporario = "$caminho.baixando"
    Invoke-WebRequest "$base/$nome" -OutFile $temporario

    $obtido = (Get-FileHash $temporario -Algorithm SHA256).Hash
    if ($obtido -ne $esperado) {
        Remove-Item $temporario
        throw "O SHA-256 de $nome não confere. Esperado $esperado, veio $obtido. Nada foi guardado."
    }

    Move-Item -Force $temporario $caminho
    Write-Host "$nome baixado e conferido."
}

Write-Host "Modelo pronto em $((Resolve-Path $Destino).Path)"
