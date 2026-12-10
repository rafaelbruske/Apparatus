# Mostra o endereço de um CEP. Usa a internet: o número digitado é enviado ao ViaCEP.
# Mantenha o arquivo salvo como "UTF-8 com BOM", senão os acentos saem trocados.
param([string]$Servidor = 'https://viacep.com.br')

$utf8 = New-Object System.Text.UTF8Encoding($false)
$reader = New-Object System.IO.StreamReader([Console]::OpenStandardInput(), $utf8)
$writer = New-Object System.IO.StreamWriter([Console]::OpenStandardOutput(), $utf8)
$writer.AutoFlush = $true
$writer.NewLine = "`n"
[Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12
$consultados = @{}   # o que já foi respondido não é perguntado de novo

function Send($message) { $writer.WriteLine(($message | ConvertTo-Json -Compress -Depth 8)) }

function New-Aviso([string]$titulo, [string]$descricao) {
    @{ id = 'aviso'; title = $titulo; subtitle = $descricao; action = @{ type = 'none' } }
}

# Um resultado que o Enter digita no programa em uso e o Ctrl+Enter copia.
function New-Resultado([string]$id, [string]$titulo, [string]$descricao, [string]$valor, [int]$ordem) {
    @{
        id = $id; title = $titulo; subtitle = "$descricao  ·  Enter digita, Ctrl+Enter copia"; score = $ordem
        action = @{ type = 'insert'; text = $valor }; alt = @{ type = 'copy'; text = $valor }
    }
}

function Get-Endereco([string]$cep) {
    if ($consultados.ContainsKey($cep)) { return $consultados[$cep] }
    $pedido = [System.Net.WebRequest]::Create("$Servidor/ws/$cep/json/")
    $pedido.Timeout = 6000
    $resposta = $pedido.GetResponse()
    try {
        $leitor = New-Object System.IO.StreamReader($resposta.GetResponseStream(), $utf8)
        $dados = $leitor.ReadToEnd() | ConvertFrom-Json
    }
    finally { $resposta.Close() }
    $consultados[$cep] = $dados
    return $dados
}

function Get-Resultados([string]$texto) {
    $numeros = $texto -replace '\D', ''
    if ($numeros.Length -ne 8 -or $texto -match '[A-Za-z]') {
        return New-Aviso 'Digite os 8 números do CEP' 'Por exemplo: cep 01001-000'
    }
    $cep = $numeros -replace '^(\d{5})(\d{3})$', '$1-$2'

    try { $d = Get-Endereco $numeros }
    catch { return New-Aviso 'Não foi possível consultar o CEP' "Confira a internet e tente de novo. $($_.Exception.Message)" }
    if ($d.erro -or -not $d.localidade) { return New-Aviso "CEP $cep não encontrado" 'Confira o número' }

    $cidade = "$($d.localidade) - $($d.uf)"
    # Cidades pequenas têm um CEP só, sem rua nem bairro: o que vier vazio fica de fora.
    $completo = (@($d.logradouro, $d.bairro, $cidade, $cep) | Where-Object { $_ }) -join ', '
    $titulo = (@($d.logradouro, $d.bairro, $cidade) | Where-Object { $_ }) -join ', '

    New-Resultado 'completo' $titulo 'Endereço completo' $completo 60
    if ($d.logradouro) { New-Resultado 'rua' $d.logradouro 'Logradouro' $d.logradouro 50 }
    if ($d.bairro) { New-Resultado 'bairro' $d.bairro 'Bairro' $d.bairro 40 }
    New-Resultado 'cidade' $cidade 'Cidade' $cidade 30
    if ($d.ibge) { New-Resultado 'ibge' $d.ibge 'Código IBGE da cidade' $d.ibge 20 }
    @{
        id = 'mapa'; title = 'Ver no mapa'; subtitle = 'Abre o Google Maps no navegador'; score = 10
        action = @{ type = 'open'; target = 'https://www.google.com/maps/search/?api=1&query=' + [Uri]::EscapeDataString($completo) }
    }
}

while ($null -ne ($line = $reader.ReadLine())) {
    if ($line.Trim().Length -eq 0) { continue }
    try { $request = $line | ConvertFrom-Json } catch { continue }

    if ($request.type -eq 'query') {
        $texto = ([string]$request.query).Trim()
        # Com "Responder a todas as buscas", só um CEP inteiro interessa: o resto não vai para a internet.
        if ($request.keyword -or $texto -match '^\d{5}-?\d{3}$') { $results = @(Get-Resultados $texto) } else { $results = @() }
        Send @{ type = 'results'; id = $request.id; results = $results }
    }
    elseif ($request.type -eq 'activate') {
        Send @{ type = 'done'; id = $request.id }
    }
}
