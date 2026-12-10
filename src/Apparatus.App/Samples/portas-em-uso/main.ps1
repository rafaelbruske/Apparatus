# Mostra qual programa está usando uma porta do Windows. Não usa a internet e não encerra nada sozinho.
# Mantenha o arquivo salvo como "UTF-8 com BOM", senão os acentos saem trocados.

$utf8 = New-Object System.Text.UTF8Encoding($false)
$reader = New-Object System.IO.StreamReader([Console]::OpenStandardInput(), $utf8)
$writer = New-Object System.IO.StreamWriter([Console]::OpenStandardOutput(), $utf8)
$writer.AutoFlush = $true
$writer.NewLine = "`n"
$lidas = @()
$lidasEm = [DateTime]::MinValue

function Send($message) { $writer.WriteLine(($message | ConvertTo-Json -Compress -Depth 8)) }

# As portas em uso, pelo netstat. A palavra do estado muda com o idioma do Windows, por isso não é usada:
# uma porta TCP está "escutando" quando o outro lado é 0.0.0.0:0 ou [::]:0.
function Get-Portas {
    if (([DateTime]::Now - $script:lidasEm).TotalSeconds -lt 2) { return $script:lidas }
    $script:lidas = @(foreach ($linha in (& "$env:SystemRoot\System32\netstat.exe" -ano)) {
        $p = $linha.Trim() -split '\s+'
        if ($p[0] -ne 'TCP' -and $p[0] -ne 'UDP') { continue }
        $dono = [int]$p[-1]
        if ($dono -eq 0) { continue }   # conexões já encerradas, que não são de nenhum programa
        New-Object PSObject -Property @{
            Protocolo = $p[0]
            Porta     = [int]($p[1] -replace '^.*:', '')
            Escutando = $p[0] -eq 'TCP' -and ($p[2] -eq '0.0.0.0:0' -or $p[2] -eq '[::]:0')
            Dono      = $dono
        }
    })
    $script:lidasEm = [DateTime]::Now
    return $script:lidas
}

function Get-Programas {
    $programas = @{}
    foreach ($processo in Get-Process) { $programas[$processo.Id] = $processo }
    return $programas
}

function New-Aviso([string]$titulo, [string]$descricao) {
    @{ id = 'aviso'; title = $titulo; subtitle = $descricao; action = @{ type = 'none' } }
}

# Um programa usando uma porta. O Enter copia o comando que o encerra; o Ctrl+Enter mostra o arquivo dele.
function New-Uso($porta, [int]$dono, [string]$uso, $programas, [int]$ordem) {
    $processo = $programas[$dono]
    if ($processo) { $nome = $processo.ProcessName } else { $nome = 'Processo desconhecido' }
    $caminho = $null
    try { $caminho = $processo.Path } catch { }   # programas de outro usuário ou do sistema não informam

    $resultado = @{ id = "$porta-$dono"; title = "Porta $porta  ·  $nome"; score = $ordem }
    if ($dono -le 4) {
        $resultado.subtitle = "$uso  ·  PID $dono, é o próprio Windows"
        $resultado.action = @{ type = 'copy'; text = "$dono" }
    }
    else {
        $dica = 'Enter copia o comando para encerrar'
        if ($caminho) {
            $dica += ', Ctrl+Enter mostra o programa'
            $resultado.alt = @{ type = 'reveal'; path = $caminho }
            $resultado.icon = "path:$caminho"
        }
        $resultado.subtitle = "$uso  ·  PID $dono  ·  $dica"
        $resultado.action = @{ type = 'copy'; text = "taskkill /PID $dono /F" }
    }
    return $resultado
}

# "porta 3000": quem usa essa porta.
function Get-DaPorta([int]$porta) {
    $usos = @(Get-Portas | Where-Object { $_.Porta -eq $porta })
    if ($usos.Count -eq 0) { return New-Aviso "A porta $porta está livre" 'Nenhum programa está usando' }

    $programas = Get-Programas
    $escutando = $false
    $ordem = 100
    # Quem está escutando vem primeiro: é quem impede outro programa de abrir a porta.
    foreach ($grupo in $usos | Group-Object Dono | Sort-Object { -not ($_.Group | Where-Object { $_.Escutando }) }) {
        if ($grupo.Group | Where-Object { $_.Escutando }) { $uso = 'TCP, escutando'; $escutando = $true }
        elseif ($grupo.Group | Where-Object { $_.Protocolo -eq 'TCP' }) { $uso = 'TCP, em uma conexão' }
        else { $uso = 'UDP' }
        New-Uso $porta ([int]$grupo.Name) $uso $programas ($ordem--)
    }
    if ($escutando) {
        @{ id = 'navegador'; title = "Abrir http://localhost:$porta"; subtitle = 'No navegador'; score = 1; action = @{ type = 'open'; target = "http://localhost:$porta" } }
    }
}

# "porta" sozinho lista as portas abertas; "porta node" lista as do programa com esse nome.
function Get-Abertas([string]$filtro) {
    $programas = Get-Programas
    $abertas = @(Get-Portas | Where-Object { $_.Escutando } | Sort-Object Porta, Dono -Unique)
    if ($filtro) {
        $abertas = @($abertas | Where-Object { $programas[$_.Dono] -and $programas[$_.Dono].ProcessName.IndexOf($filtro, [StringComparison]::OrdinalIgnoreCase) -ge 0 })
        if ($abertas.Count -eq 0) { return New-Aviso "Nenhuma porta aberta por `"$filtro`"" 'Digite um número de porta ou parte do nome de um programa' }
    }
    $ordem = 100
    foreach ($a in $abertas | Select-Object -First 20) { New-Uso $a.Porta $a.Dono 'TCP, escutando' $programas ($ordem--) }
}

function Get-Resultados([string]$texto) {
    if ($texto -match '^\d+$') {
        if ($texto.Length -gt 5 -or [int]$texto -lt 1 -or [int]$texto -gt 65535) { return New-Aviso 'Essa porta não existe' 'As portas vão de 1 a 65535' }
        return Get-DaPorta ([int]$texto)
    }
    return Get-Abertas $texto
}

while ($null -ne ($line = $reader.ReadLine())) {
    if ($line.Trim().Length -eq 0) { continue }
    try { $request = $line | ConvertFrom-Json } catch { continue }

    if ($request.type -eq 'query') {
        # Sem a palavra "porta" não há como saber que a busca é sobre portas.
        if ($request.keyword) { $results = @(Get-Resultados ([string]$request.query).Trim()) } else { $results = @() }
        Send @{ type = 'results'; id = $request.id; results = $results }
    }
    elseif ($request.type -eq 'activate') {
        Send @{ type = 'done'; id = $request.id }
    }
}
