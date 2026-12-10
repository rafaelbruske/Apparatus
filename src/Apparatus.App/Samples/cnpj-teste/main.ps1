# Gera e confere números de CPF e CNPJ para testes. Não usa a internet.
# As pastas "cpf-teste" e "cnpj-teste" têm este mesmo script; o -Tipo no extension.json decide qual ele atende.
# Mantenha o arquivo salvo como "UTF-8 com BOM", senão os acentos saem trocados.
param([ValidateSet('cpf', 'cnpj')][string]$Tipo = 'cpf')

$utf8 = New-Object System.Text.UTF8Encoding($false)
$reader = New-Object System.IO.StreamReader([Console]::OpenStandardInput(), $utf8)
$writer = New-Object System.IO.StreamWriter([Console]::OpenStandardOutput(), $utf8)
$writer.AutoFlush = $true
$writer.NewLine = "`n"
$random = New-Object System.Random
$alfabeto = '0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ'

function Send($message) { $writer.WriteLine(($message | ConvertTo-Json -Compress -Depth 8)) }

# Dígito verificador (módulo 11). Cada caractere vale o seu código ASCII menos 48:
# '0' a '9' valem 0 a 9 e, no CNPJ alfanumérico, 'A' vale 17, 'B' vale 18...
function Get-Digito([string]$texto, [int[]]$pesos) {
    $soma = 0
    for ($i = 0; $i -lt $texto.Length; $i++) { $soma += ([int][char]$texto[$i] - 48) * $pesos[$i] }
    $resto = $soma % 11
    if ($resto -lt 2) { return 0 }
    return 11 - $resto
}

function Add-DigitosCpf([string]$base) {
    $base += Get-Digito $base (10..2)
    $base += Get-Digito $base (11..2)
    return $base
}

function Add-DigitosCnpj([string]$base) {
    $base += Get-Digito $base @(5, 4, 3, 2, 9, 8, 7, 6, 5, 4, 3, 2)
    $base += Get-Digito $base @(6, 5, 4, 3, 2, 9, 8, 7, 6, 5, 4, 3, 2)
    return $base
}

function Format-Cpf([string]$n) { $n -replace '^(.{3})(.{3})(.{3})(.{2})$', '$1.$2.$3-$4' }
function Format-Cnpj([string]$n) { $n -replace '^(.{2})(.{3})(.{3})(.{4})(.{2})$', '$1.$2.$3/$4-$5' }

function Get-CpfNovo {
    do { $base = -join (1..9 | ForEach-Object { $random.Next(10) }) } while ($base -match '^(.)\1+$')
    Add-DigitosCpf $base
}

function Get-CnpjNovo {
    $raiz = -join (1..8 | ForEach-Object { $random.Next(10) })
    Add-DigitosCnpj ($raiz + '0001')   # 0001 = matriz
}

function Get-CnpjAlfanumericoNovo {
    do { $base = -join (1..12 | ForEach-Object { $alfabeto[$random.Next($alfabeto.Length)] }) } while ($base -notmatch '[A-Z]')
    Add-DigitosCnpj $base
}

# Um resultado que o Enter digita no programa em uso e o Ctrl+Enter copia.
function New-Resultado([string]$id, [string]$valor, [string]$descricao) {
    @{
        id = $id; title = $valor; subtitle = "$descricao  ·  Enter digita, Ctrl+Enter copia"
        action = @{ type = 'insert'; text = $valor }; alt = @{ type = 'copy'; text = $valor }
    }
}

function Get-Gerados {
    if ($Tipo -eq 'cpf') {
        $cpf = Get-CpfNovo
        New-Resultado 'formatado' (Format-Cpf $cpf) 'CPF de teste'
        New-Resultado 'numeros' $cpf 'CPF de teste, sem pontuação'
    }
    else {
        $cnpj = Get-CnpjNovo
        New-Resultado 'formatado' (Format-Cnpj $cnpj) 'CNPJ de teste'
        New-Resultado 'numeros' $cnpj 'CNPJ de teste, sem pontuação'
        $alfa = Get-CnpjAlfanumericoNovo
        New-Resultado 'alfa' (Format-Cnpj $alfa) 'CNPJ alfanumérico (formato novo)'
        New-Resultado 'alfa-numeros' $alfa 'CNPJ alfanumérico, sem pontuação'
    }
}

# "cpf 529.982.247-25" confere o número em vez de gerar outro.
function Get-Conferencia([string]$texto) {
    $limpo = ($texto -replace '[^0-9A-Za-z]', '').ToUpperInvariant()
    $nome = $Tipo.ToUpperInvariant()
    if ($Tipo -eq 'cpf') { $tamanho = 11; $formato = '^\d{11}$' } else { $tamanho = 14; $formato = '^[0-9A-Z]{12}\d{2}$' }

    if ($limpo.Length -ne $tamanho) {
        return @{ id = 'incompleto'; title = "Digite os $tamanho caracteres para conferir o $nome"; subtitle = "Até agora: $($limpo.Length). Apague o texto para gerar um novo."; action = @{ type = 'none' } }
    }

    $valido = $false
    if ($limpo -match $formato -and $limpo -notmatch '^(.)\1+$') {
        $base = $limpo.Substring(0, $tamanho - 2)
        if ($Tipo -eq 'cpf') { $valido = (Add-DigitosCpf $base) -ceq $limpo } else { $valido = (Add-DigitosCnpj $base) -ceq $limpo }
    }
    if ($Tipo -eq 'cpf') { $bonito = Format-Cpf $limpo } else { $bonito = Format-Cnpj $limpo }

    if ($valido) { return New-Resultado 'valido' $bonito "$nome válido" }
    return @{ id = 'invalido'; title = "$bonito não é um $nome válido"; subtitle = 'Os dígitos verificadores não conferem'; action = @{ type = 'none' } }
}

while ($null -ne ($line = $reader.ReadLine())) {
    if ($line.Trim().Length -eq 0) { continue }
    try { $request = $line | ConvertFrom-Json } catch { continue }

    if ($request.type -eq 'query') {
        $texto = ([string]$request.query).Trim()
        if ($texto.Length -eq 0) { $results = @(Get-Gerados) } else { $results = @(Get-Conferencia $texto) }
        Send @{ type = 'results'; id = $request.id; results = $results }
    }
    elseif ($request.type -eq 'activate') {
        Send @{ type = 'done'; id = $request.id }
    }
}
