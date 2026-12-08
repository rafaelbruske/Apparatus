# Como lançar uma versão

O **GitHub compila o instalador e publica a release**. Você prepara a `master` e manda lançar, pelo botão na aba Actions ou enviando uma tag. Se
qualquer verificação falhar, o workflow para **antes** de criar a release: nada incompleto é publicado.

## Passo a passo

1. Suba a versão no `<Version>` do [`Directory.Build.props`](../Directory.Build.props) (a sequência é 0.9.x), no próprio pull request da mudança ou num só para
   isso, e deixe tudo mesclado na `master` (ela só aceita mudanças por pull request).
2. No GitHub, abra a aba **Actions**, escolha **Criar release** à esquerda e clique em **Run workflow**. Deixe a branch `master`, **digite a versão**
   que vai lançar (por exemplo `0.9.28`, sem o `v`) e confirme no botão verde. **A publicação é direta e pública**, sem rascunho.
3. Acompanhe a execução na mesma aba. Leva alguns minutos. Não mescle outro pull request enquanto ela roda.
4. Quando termina, a release "Apparatus v0.9.28" já está **publicada**, com a tag `v0.9.28` criada no commit que foi compilado, as notas geradas a
   partir dos pull requests mesclados desde a release anterior e o instalador, o zip portátil e os arquivos de atualização anexados.
5. Baixe o `Setup.exe` da release e instale pelo Explorador de Arquivos (duplo clique) para conferir. O build do GitHub não passa por nenhum teste
   de tela: quem confere o programa é você.

**Pela tag (reserva):** em vez do passo 2, atualize o clone (`git switch master` e `git pull`), crie a tag **em cima da `master`**, `v` + a versão do
código, e envie: `git tag v0.9.28` e `git push origin v0.9.28`. O comando `.\build\get-version.ps1` mostra o número.

O `build\release.ps1` continua servindo para gerar um instalador **local**, para testar antes de lançar.

## O que o workflow faz, nesta ordem (`.github/workflows/release.yml`)

Roda num Windows do GitHub (`windows-latest`). Cada passo que falha encerra tudo:

1. **Versão:** o número é sempre o do `Directory.Build.props`.
   - Pelo botão: só aceita a `master`, exige que o texto digitado seja esse número (espaços em volta são ignorados) e recusa uma versão que já tem tag.
   - Pela tag: só aceita `vX.Y.Z` com esse número. Uma tag como `v1.2.3-teste` casa com o gatilho do GitHub, mas é recusada aqui.
2. **Commit na `master`:** recusa lançar um commit que não foi mesclado.
3. **.NET:** instala o SDK da versão do `global.json`.
4. **Testes:** `dotnet test tests/Apparatus.Core.Tests` (tem de ficar verde).
5. **vpk:** instala o empacotador do Velopack na versão que o app usa (1.2.161).
6. **Instalador:** `build\release.ps1 -Version X.Y.Z`. O script **falha se faltar algum arquivo de licença** (os do .NET e do Windows App SDK
   são copiados do cache do NuGet). Para um teste local sem as licenças existe `-AllowMissingLicenses`; o workflow nunca o usa.
7. **Conferência:** `build\verify-release.ps1 -Version X.Y.Z`, que você também pode rodar à mão depois do `release.ps1`. Confere:
   - o `Setup.exe` (com tamanho plausível, mais de 40 MB), o zip portátil, o pacote completo, o `RELEASES` e o `releases.win.json`;
   - que o `releases.win.json` lista esta versão, com o tamanho e o SHA-256 do arquivo que está na pasta;
   - que o `Apparatus.exe` diz ser desta versão;
   - que as licenças estão na pasta publicada **e dentro do pacote** que o instalador e as atualizações entregam.
8. **Publicação:** cria a release (sem rascunho) com as notas geradas, agrupadas por rótulo (`.github/release.yml`), e anexa tudo de
   `artifacts\releases`. Pelo botão, é aqui que a tag é criada. Falha se não houver arquivo para anexar.

Duas execuções não rodam ao mesmo tempo (`concurrency`): a segunda espera a primeira.

## Quando o workflow falha

- Veja o passo marcado em vermelho na aba Actions; a mensagem diz o que faltou.
- **Pelo botão,** se falhou **antes** do passo 8, não há release nem tag para apagar. Corrija na `master` (por pull request) e use o botão de novo.
- **Pela tag,** se falhou **antes** do passo 8, nenhuma release foi criada. Corrija na `master`, apague a tag e crie de novo:
  `git push origin --delete v0.9.28` e `git tag -d v0.9.28`.
- Se falhou **no** passo 8, olhe as páginas Releases (inclusive rascunhos) e Tags: apague o que tiver sido criado e refaça.
- Se o passo 8 falhar com `Resource not accessible by integration` depois de a `master` ter andado durante a execução, lance de novo: a documentação da
  ação avisa que o token do workflow pode não conseguir criar a tag num commit que já não é o mais recente.

## Por que é assim

- **Botão com a versão digitada (08/12/2026, pedido do dono).** Lançar sem terminal, mas sem publicar com dois cliques distraídos: quem lança tem de
  saber o que está lançando. A tag nasce só no passo 8, então uma falha antes dele não deixa tag para apagar. O envio de tag continua funcionando como
  reserva, ao menos até o botão ter publicado uma release com sucesso. Não há publicação automática a cada merge: a versão também sobe para gerar
  instaladores de teste. O texto digitado chega ao script por variável de ambiente, nunca colado dentro dele.

- **Publicação direta, sem rascunho.** Decisão do dono do projeto. Como não há como conferir o instalador antes de ele ficar público, as
  verificações do workflow são rigorosas: é por isso que ele compara o feed com o arquivo e olha dentro do pacote.
- **A versão fica no código, em um só lugar** (`<Version>` do `Directory.Build.props`, desde 26/11/2026). Antes ela vinha só da tag ou do `-Version`, e o
  projeto guardava um `0.7.0` esquecido, que era o que a build local mostrava. Agora a build local, o instalador local e a release dizem o mesmo número; o
  `build\get-version.ps1` é quem o lê, o workflow recusa uma tag diferente e o teste `AppVersionTests` reprova um `.csproj` que defina a própria versão. A
  verificação dos pull requests continua usando `-Version 0.0.1`, de propósito, para o ensaio nunca se confundir com uma versão de verdade.
- **As notas agrupam por rótulo** (`.github/release.yml`): `enhancement` em Novidades, `bug` em Correções, `documentation` em Documentação e o
  resto em Outras mudanças. Um pull request com o rótulo `ignore-for-release` não aparece. O título do pull request é o texto da nota: escreva-o
  como uma frase para o usuário.
- **O instalador do GitHub também não é assinado.** O SmartScreen avisa como antes (`docs/ASSINATURA.md`).
- **A ação que publica é fixada pelo SHA do commit** (26/11/2026: `softprops/action-gh-release`, `v3.0.4`, `8a0cd651…`). Ela é de terceiro, roda com
  `contents: write` e entrega o que os usuários instalam e recebem como atualização. Uma tag (`v3`, ou mesmo `v3.0.4`) pode ser apontada para outro código
  por quem controla o repositório da ação; um SHA não. As ações do próprio GitHub (`actions/checkout`, `actions/setup-dotnet`) continuam por tag.
  - **O custo:** correções não chegam sozinhas, e o GitHub **não gera alerta do Dependabot** para ação fixada por SHA. O
    `.github/dependabot.yml` abre, uma vez por mês, um pull request com as versões novas (`docs/VERIFICACAO-PR.md`).
  - **Para atualizar:** `git ls-remote --tags https://github.com/softprops/action-gh-release "vX.Y.Z*"` e use o SHA da linha terminada em `^{}` (o do
    commit; sem essa linha, a tag é simples e o único SHA já é o do commit). Troque o SHA e o comentário no `release.yml`, num pull request, depois de ler as
    notas da versão. O `release.yml` só roda numa tag, então o pull request não exercita essa linha.

## Verificado e não verificado

- **Verificado (nesta máquina):** os 770 testes passam com o mesmo comando do workflow; o `release.ps1` gera o instalador numa pasta de teste e a
  conferência dá OK; a conferência falha, com a mensagem certa, para versão errada e para licença faltando; o `release.ps1` aborta, antes de empacotar,
  quando uma licença não é encontrada; o YAML e a sintaxe PowerShell de cada passo leem sem erro; a regra do nome da tag aceita `v0.9.16` e `v1.0.0` e recusa
  `v1.2.3-teste`, `va.b.c` e `v1.2`.
- **Já visto no GitHub** (26/11/2026, pela verificação dos pull requests, que repete os passos 3 a 7 com uma versão descartável; `docs/VERIFICACAO-PR.md`): o
  runner restaura e compila o app sem a máquina do mantenedor, o `setup-dotnet` acha o SDK do `global.json`, o `vpk` fica no `PATH`, o `release.ps1` gera o
  `Setup.exe` (82 MB) sem faltar licença e a conferência dá OK.
- **Verificado nesta máquina (08/12/2026, com o botão):** o YAML lê sem erro e os passos 1 e 2, extraídos do arquivo e executados no Windows PowerShell
  contra um repositório descartável, aceitam e recusam o esperado: versão certa, errada, vazia, com `v` ou com trecho de código; outra branch (inclusive
  `Master`); versão que já tem tag; remoto inacessível; tag certa, de outra versão ou fora do formato; commit dentro e fora da `master`.
- **Não verificado:** o workflow de release **nunca rodou**. Só a primeira execução mostra: o botão e o campo na tela do GitHub (aparecem depois que o arquivo
  chega à `master`), os passos no PowerShell 7 do runner, se o `GITHUB_TOKEN` pode escrever (Settings → Actions → General → Workflow permissions), a criação da
  tag e da release pela ação, se as notas saem agrupadas e se o `Setup.exe` gerado lá instala e abre. Espere ajustes na primeira tentativa; uma execução que
  falha antes do passo 8 não deixa nada publicado.

## Atualização automática pelo GitHub (25/11/2026)

Em Configurações → Atualizações e dados, o botão **Usar o GitHub** preenche o campo "De onde vêm as atualizações" com
`https://github.com/rafaelbruske/Apparatus` e liga a verificação diária (sem reiniciar). É **opt-in**: a fonte vem vazia e nada é consultado até o usuário
clicar (ou digitar um endereço). Quem digita o endereço de um repositório (`https://github.com/dono/repo`, também de um fork) tem o mesmo comportamento;
pasta e endereço web comuns continuam como antes.

- **Por que o `GithubSource` e não o endereço de download da release:** com um endereço web comum o Velopack acrescenta ao pedido informações da máquina
  (medi `?arch=x64&os=win&rid=win-x64`) e, segundo o código da biblioteca, pode acrescentar a versão instalada e um identificador anônimo da instalação.
  O `GithubSource` faz o contrário: pergunta à API qual é a release mais recente e **compara no próprio app**.
- **Medido** com um servidor de gravação no lugar do GitHub (programa de teste na pasta temporária, fora do repositório): o pedido do `GithubSource` é só
  `GET https://api.github.com/repos/rafaelbruske/Apparatus/releases?per_page=10&page=1` com o cabeçalho `Accept`, mais o `User-Agent: Velopack/1.2.161` que o
  cliente HTTP padrão da biblioteca manda (visto no teste do endereço web comum, que usa o mesmo cliente). Nem a versão do Apparatus nem identificador algum vão junto. O GitHub vê, como em qualquer pedido, o IP.
- **Limite do GitHub:** sem autenticação são 60 pedidos por hora por IP. Uma verificação por dia não chega perto, mas numa rede compartilhada o GitHub pode recusar;
  a tela mostra a mensagem de erro e a verificação seguinte tenta de novo.
- Só vê **releases estáveis** (o app não pede pré-lançamentos). Rascunhos não aparecem sem autenticação.
- **Não verificado:** contra o GitHub de verdade, porque ainda não existe release feita pelo workflow. Falta ver, depois da primeira: se o app acha a release,
  baixa o pacote completo e se atualiza (o `releases.win.json` e o `.nupkg` precisam estar entre os arquivos da release, o que o workflow faz); a aparência
  com o tema claro e com DPI alto; e a primeira verificação feita pelo temporizador diário (a verificação "Verificar agora" usa o mesmo caminho).

## Ideias para depois

- **Pacote delta** (atualização de poucos MB em vez de ~75 MB): depois que existir uma release feita pelo workflow, baixar a release anterior com
  `vpk download github` antes do `release.ps1`; o script já cria o delta quando o pacote anterior está na pasta. Tem de tolerar a primeira release (que
  não tem anterior), e a conferência passaria a esperar o `*-delta.nupkg` também.
