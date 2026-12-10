# Sua extensão do Apparatus.
#
# Para usar: ative em Configurações > Extensões, abra o launcher e digite a sua palavra seguida de um texto.
# Para mudar: edite a função Get-Resultados logo abaixo, salve e clique em "Recarregar" nas configurações.
# Guia completo: https://github.com/rafaelbruske/Apparatus/blob/master/docs/EXTENSOES.md
#
# Mantenha este arquivo salvo como "UTF-8 com BOM", senão os acentos saem trocados.

# Recebe o que foi digitado depois da sua palavra e devolve a lista que o launcher mostra.
function Get-Resultados([string]$texto) {
    if ($texto.Length -eq 0) {
        return @{ id = 'ajuda'; title = 'Digite um texto'; subtitle = 'Este exemplo muda maiúsculas e minúsculas e pesquisa na web'; action = @{ type = 'none' } }
    }

    # Cada bloco @{ } é uma linha da lista. "action" é o que o Enter faz e "alt" é o que o Ctrl+Enter faz.
    # Tipos de ação: insert (digita no programa em uso), copy (copia), open (abre site, pasta ou programa), none.
    $maiusculas = $texto.ToUpper()
    @{
        id = 'maiusculas'; title = $maiusculas; subtitle = 'Em maiúsculas  ·  Enter digita, Ctrl+Enter copia'
        action = @{ type = 'insert'; text = $maiusculas }; alt = @{ type = 'copy'; text = $maiusculas }
    }

    $minusculas = $texto.ToLower()
    @{
        id = 'minusculas'; title = $minusculas; subtitle = 'Em minúsculas  ·  Enter digita, Ctrl+Enter copia'
        action = @{ type = 'insert'; text = $minusculas }; alt = @{ type = 'copy'; text = $minusculas }
    }

    @{
        id = 'pesquisar'; title = "Pesquisar '$texto' na web"; subtitle = 'Enter abre o navegador'
        action = @{ type = 'open'; target = 'https://www.google.com/search?q=' + [uri]::EscapeDataString($texto) }
    }
}

# ---------------------------------------------------------------------------------------------------------------
# Daqui para baixo é a conversa com o Apparatus: uma linha de JSON por mensagem. Normalmente não precisa mexer.

$utf8 = New-Object System.Text.UTF8Encoding($false)
$reader = New-Object System.IO.StreamReader([Console]::OpenStandardInput(), $utf8)
$writer = New-Object System.IO.StreamWriter([Console]::OpenStandardOutput(), $utf8)
$writer.AutoFlush = $true
$writer.NewLine = "`n"

function Send($message) { $writer.WriteLine(($message | ConvertTo-Json -Compress -Depth 8)) }

while ($null -ne ($line = $reader.ReadLine())) {
    if ($line.Trim().Length -eq 0) { continue }
    try { $request = $line | ConvertFrom-Json } catch { continue }

    if ($request.type -eq 'query') {
        $results = @(Get-Resultados (([string]$request.query).Trim()))
        Send @{ type = 'results'; id = $request.id; results = $results }
    }
    elseif ($request.type -eq 'activate') {
        Send @{ type = 'done'; id = $request.id }
    }
}
