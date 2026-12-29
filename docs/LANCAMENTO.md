# Como lançar uma versão

O **GitHub compila o instalador e publica a release**. Você prepara a `master` e manda lançar pelo botão na aba Actions. Se
qualquer verificação falhar, o workflow para **antes** de criar a release: nada incompleto é publicado.

## Passo a passo

1. Suba a versão no `<Version>` do [`Directory.Build.props`](../Directory.Build.props) (a sequência é 0.9.x), no próprio pull request da mudança ou num só para
   isso, e deixe tudo mesclado na `master` (ela só aceita mudanças por pull request).
2. No GitHub, abra a aba **Actions**, escolha **Criar release** à esquerda e clique em **Run workflow**. Deixe a branch `master`, **digite a versão**
   que vai lançar (por exemplo `0.9.30`, sem o `v`) e confirme no botão verde. **A publicação é direta e pública**, sem rascunho.
3. Acompanhe a execução na mesma aba. Leva alguns minutos. Não mescle outro pull request enquanto ela roda.
4. Quando termina, a release "Apparatus v0.9.30" já está **publicada**, com a tag `v0.9.30` criada no commit que foi compilado, as notas geradas a
   partir dos pull requests mesclados desde a release anterior e o instalador, o zip portátil e os arquivos de atualização anexados.
5. Baixe o `Setup.exe` da release e instale pelo Explorador de Arquivos (duplo clique) para conferir. O build do GitHub não passa por nenhum teste
   de tela: quem confere o programa é você.

O comando `.\build\get-version.ps1` mostra a versão do código. **Enviar uma tag não lança nada**, e uma tag `vX.Y.Z` criada à mão faz o botão recusar
essa versão: apague-a (`git push origin --delete v0.9.30` e `git tag -d v0.9.30`).

O `build\release.ps1` continua servindo para gerar um instalador **local**, para testar antes de lançar.

**Numeração dos instaladores de teste (15/12/2026):** use o próximo número da release com o sufixo `-teste.N`, por exemplo
`.\build\release.ps1 -Version 0.9.34-teste.1 -Output artifacts\teste-0.9.34-teste.1` e `.\build\verify-release.ps1 -Version 0.9.34-teste.1 -Output ...`.
Esse número fica **abaixo** da release de verdade (0.9.34-teste.2 < 0.9.34) e acima da anterior (0.9.33), então a release real atualiza
a versão de teste sem desinstalar. Quatro partes (`0.9.34.1`) o Velopack recusa (exige 3 partes, SemVer2), e um número como `0.9.41`
ficaria acima das próximas releases.

## O que o workflow faz, nesta ordem (`.github/workflows/release.yml`)

Roda num Windows do GitHub (`windows-latest`). Cada passo que falha encerra tudo:

1. **Versão:** o número é sempre o do `Directory.Build.props`. Só aceita a `master`, exige que o texto digitado seja esse número (espaços em volta são
   ignorados) e recusa uma versão que já tem tag.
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
   `artifacts\releases`. É aqui que a tag é criada. Falha se não houver arquivo para anexar.

Duas execuções não rodam ao mesmo tempo (`concurrency`): a segunda espera a primeira.

## Quando o workflow falha

- Veja o passo marcado em vermelho na aba Actions; a mensagem diz o que faltou.
- Se falhou **antes** do passo 8, não há release nem tag para apagar. Corrija na `master` (por pull request) e use o botão de novo.
- Se falhou **no** passo 8, olhe as páginas Releases (inclusive rascunhos) e Tags: apague o que tiver sido criado e refaça.
- Se o passo 8 falhar com `Resource not accessible by integration` depois de a `master` ter andado durante a execução, lance de novo: a documentação da
  ação avisa que o token do workflow pode não conseguir criar a tag num commit que já não é o mais recente.

## Por que é assim

- **Botão com a versão digitada (08/12/2026, pedido do dono).** Lançar sem terminal, mas sem publicar com dois cliques distraídos: quem lança tem de
  saber o que está lançando. A tag nasce só no passo 8, então uma falha antes dele não deixa tag para apagar. Não há publicação automática a cada merge:
  a versão também sobe para gerar instaladores de teste. O texto digitado chega ao script por variável de ambiente, nunca colado dentro dele.
- **O botão é o único caminho (08/12/2026, decisão do dono).** O envio de tag, que era o jeito original, saiu depois de o botão publicar a `v0.9.29`: uma
  tag enviada publicava sem pedir confirmação, e esse caminho nunca tinha rodado no GitHub. O custo é não ter reserva se o botão falhar; para tê-la de
  volta, restaure o gatilho `push: tags` e a conferência do nome da tag, por pull request.
- **Publicação direta, sem rascunho.** Decisão do dono do projeto. Como não há como conferir o instalador antes de ele ficar público, as
  verificações do workflow são rigorosas: é por isso que ele compara o feed com o arquivo e olha dentro do pacote.
- **A versão fica no código, em um só lugar** (`<Version>` do `Directory.Build.props`, desde 26/11/2026). Antes ela vinha só da tag ou do `-Version`, e o
  projeto guardava um `0.7.0` esquecido, que era o que a build local mostrava. Agora a build local, o instalador local e a release dizem o mesmo número; o
  `build\get-version.ps1` é quem o lê, o workflow recusa uma confirmação diferente e o teste `AppVersionTests` reprova um `.csproj` que defina a própria versão. A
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
    notas da versão. O `release.yml` só roda pelo botão, então o pull request não exercita essa linha.

## Verificado e não verificado

- **No GitHub (08/12/2026, primeira release, [`v0.9.29`](https://github.com/rafaelbruske/Apparatus/releases/tag/v0.9.29), pelo botão):** o workflow foi até
  o fim; o `GITHUB_TOKEN` criou a tag no commit do topo da `master` e a release pública, sem rascunho; os seis arquivos foram anexados (`Setup.exe` de
  82 MB, zip portátil, pacote completo, `RELEASES`, `releases.win.json` e `assets.win.json`); e as notas saíram agrupadas por rótulo. Como era a primeira,
  elas listam todos os pull requests até ali.
- **Antes, nesta máquina:** os testes com o mesmo comando do workflow; o `release.ps1` e a conferência, que falha para versão errada e para licença
  faltando; o `release.ps1` abortando quando falta uma licença; e as verificações de versão e de `master`, extraídas do arquivo e executadas no Windows
  PowerShell contra um repositório descartável (confirmação errada, vazia, com `v` ou com trecho de código; outra branch; versão que já tem tag; remoto
  inacessível; commit fora da `master`).
- **Não verificado:** instalar pelo `Setup.exe` gerado no GitHub (o dono recebeu a versão pela atualização do app) e ver, no GitHub, o botão recusar uma
  execução.

## Atualização pelo GitHub (25/11/2026; repositório fixo desde a 0.9.37)

O app procura atualizações em um único lugar, escrito no código: `UpdateSources.OfficialGithubRepository`
(`https://github.com/rafaelbruske/Apparatus`). Não há mais campo de origem na tela. Em Configurações → Atualizações e dados há a chave
**Atualizações automáticas** (desligada por padrão: o app só consulta o GitHub sozinho se o usuário ligar), a frequência (diária, semanal ou mensal) e o
botão **Verificar agora**. A data da última verificação fica em `last-update-check.txt`, na pasta de dados; com a chave ligada o app olha de hora em hora
se o período passou.
Quem tinha um repositório do GitHub configurado numa versão anterior fica com a chave ligada; pasta e endereço web deixaram de ser aceitos.

- **Atalho na área de trabalho:** o `release.ps1` empacota com `--shortcuts StartMenuRoot`. O atalho da área de trabalho é pedido no app (primeira
  configuração ou Configurações → Geral) e é uma cópia do atalho do menu Iniciar. Pelo código do Velopack (ramo `develop`, lido em 22/12/2026), a
  atualização não apaga o atalho de quem já tinha, mantém os atalhos que apontam para a instalação e a desinstalação os remove. **Verificado** numa
  atualização real (23/12/2026, pelo dono): um atalho excluído à mão não é recriado. **Não verificado:** um atalho existente continuar depois da atualização.
- **Fork:** quem publica as próprias releases troca a constante pelo endereço do fork, antes de gerar o instalador.
- **Testar uma versão local:** instalar pelo `Setup.exe` gerado; não há mais como apontar o app para uma pasta.
- **Por que o `GithubSource` e não o endereço de download da release:** com um endereço web comum o Velopack acrescenta ao pedido informações da máquina
  (medi `?arch=x64&os=win&rid=win-x64`) e, segundo o código da biblioteca, pode acrescentar a versão instalada e um identificador anônimo da instalação.
  O `GithubSource` faz o contrário: pergunta à API qual é a release mais recente e **compara no próprio app**.
- **Medido** com um servidor de gravação no lugar do GitHub (programa de teste na pasta temporária, fora do repositório): o pedido do `GithubSource` é só
  `GET https://api.github.com/repos/rafaelbruske/Apparatus/releases?per_page=10&page=1` com o cabeçalho `Accept`, mais o `User-Agent: Velopack/1.2.161` que o
  cliente HTTP padrão da biblioteca manda (visto no teste do endereço web comum, que usa o mesmo cliente). Nem a versão do Apparatus nem identificador algum vão junto. O GitHub vê, como em qualquer pedido, o IP.
- **Limite do GitHub:** sem autenticação são 60 pedidos por hora por IP. Uma verificação por dia não chega perto, mas numa rede compartilhada o GitHub pode recusar;
  a tela mostra a mensagem de erro e a verificação seguinte tenta de novo.
- Só vê **releases estáveis** (o app não pede pré-lançamentos). Rascunhos não aparecem sem autenticação.
- **Verificado contra o GitHub (08/12/2026, pelo dono):** o app instalado na 0.9.28 se atualizou para a 0.9.29 publicada.
- **Não verificado:** a aparência com o tema claro e com DPI alto e a verificação feita pelo temporizador diário ("Verificar agora" usa o mesmo caminho).

## Rascunho das notas da 0.9.34 (o notch)

As notas da release saem dos títulos dos pull requests (`.github/release.yml`); para o que precisa de explicação, acrescente este texto à release publicada:

> **Notch:** painel que desce do topo da tela, com cartões em páginas: timer, mídia, área de transferência, relógio, data, contador, disco, nota, tarefas,
> desempenho do PC, previsão do tempo, desligar o PC (com aviso opcional), atalhos e aplicativos. O lápis edita o painel no próprio painel. Opcional, desligado
> por padrão.
>
> **Temperaturas (opcional):** ligar instala um pequeno serviço do Windows, que pede permissão de administrador uma vez. **A temperatura da placa de vídeo
> funciona assim; a do processador também precisa do driver [PawnIO](https://pawnio.eu), que você instala por conta própria** (o Apparatus não o instala).
> Desinstalar o Apparatus remove o serviço, e o Windows pede permissão de novo. Os executáveis ainda não são assinados, então o aviso de permissão mostra
> "Editor desconhecido".
>
> **Desligar o PC:** o Windows fecha os programas abertos sem perguntar se quer salvar.

## Ideias para depois

- **Pacote delta** (atualização de poucos MB em vez de ~75 MB): agora que existe uma release feita pelo workflow, baixar a release anterior com
  `vpk download github` antes do `release.ps1`; o script já cria o delta quando o pacote anterior está na pasta. Tem de tolerar a primeira release (que
  não tem anterior), e a conferência passaria a esperar o `*-delta.nupkg` também.
