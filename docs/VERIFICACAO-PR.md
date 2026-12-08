# Verificação dos pull requests

Todo pull request para a `master` passa por uma verificação automática no GitHub (`.github/workflows/ci.yml`, workflow **"Verificar"**). Com ela marcada
como obrigatória, a `master` só aceita o que compila, passa nos testes e ainda consegue gerar o instalador.

## O que roda

Um único trabalho, **"Compilar e testar"**, num Windows do GitHub. Acontece em cada pull request para a `master`, em cada commit novo dele (o que ainda
estiver rodando para a versão anterior é cancelado) e de novo na `master` depois do merge. Também pode ser disparado à mão na aba Actions.

1. **Compila o app** (`Apparatus.App`, Release, x64) e os quatro projetos `Apparatus.E2E.*`. Esses últimos só são **compilados**, nunca executados (eles
   apertam teclas de verdade), para que uma mudança que os quebre apareça.
2. **Roda os testes unitários** (`tests/Apparatus.Core.Tests`).
3. **Confere a sintaxe dos scripts de `build\`** (`release.ps1` e `verify-release.ps1`). Um erro de digitação ali só apareceria no dia da release.
4. **Ensaia o instalador:** instala o `vpk`, roda o `release.ps1` com uma versão descartável (`0.0.1`, numa pasta `artifacts\ensaio`) e o
   `verify-release.ps1`. Nada é publicado. Pega, antes de um lançamento, licença faltando, publicação quebrada ou pacote que não bate com o feed.

Qualquer passo que falhe deixa o pull request vermelho, com a mensagem do passo (erros de sintaxe aparecem como anotação no arquivo e na linha).

## O que o dono do projeto precisa fazer (uma vez)

O workflow sozinho só **avisa**; para **impedir** o merge de um pull request vermelho é preciso marcar a verificação como obrigatória:

1. Abra um pull request qualquer para a `master` e espere o "Compilar e testar" rodar uma vez. O GitHub só oferece na lista as verificações que já rodaram
   nos últimos dias.
2. Settings → Branches → a regra da `master` (ou Rulesets, se foi assim que a proteção foi criada) → **Require status checks to pass before merging**.
3. Procure e marque **"Compilar e testar"**. Vale também marcar **Require branches to be up to date before merging** (assim a verificação é feita sobre a
   `master` mais recente, não sobre uma base antiga).

Se alguém renomear o trabalho no `ci.yml`, a regra deixa de achar a verificação e o merge fica travado (ou, pior, passa sem ela): mude os dois juntos.

## Por que é assim

- **Um trabalho só, e o ensaio do instalador sempre.** O custo é de alguns minutos num repositório público (gratuito), e o ensaio é o que mais protege: o
  `release.ps1` é a parte mais frágil do processo e só era exercitado no dia de lançar. Com ele em todo pull request, o dia do lançamento deixa de ser a primeira vez
  que o runner do GitHub compila o app. Se ficar lento ou instável, o passo 4 pode virar um trabalho separado que só roda quando mudam `build\`, os `.csproj`,
  o `global.json` ou os workflows.
- **Os testes de tela não rodam aqui.** Teclado, mouse, DPI e tema dependem de uma sessão de usuário real; seguem como verificação manual, descrita nos
  documentos (`docs/PENDENCIAS.md`).
- **`contents: read`:** a verificação não precisa escrever em nada; um pull request vindo de um fork roda sem acesso a segredos.
- **Cancelar o que ficou velho:** um novo commit no mesmo pull request cancela a verificação anterior, para não gastar tempo com código já substituído.

## Pull requests do Dependabot (26/11/2026)

O `.github/dependabot.yml` faz o GitHub abrir pull requests sozinho. Eles passam por esta mesma verificação (os workflows não usam segredos, então rodam com o
acesso reduzido do Dependabot). O GitHub só lê o arquivo na `master`.

| O quê | Quando | Por quê |
|---|---|---|
| Ações dos workflows (`github-actions`) | Uma vez por mês | Volume baixo, e é o único aviso de versão nova da ação fixada por SHA (`docs/LANCAMENTO.md`); o Dependabot troca o SHA e o comentário. |
| Pacotes NuGet | Só correções de segurança (`open-pull-requests-limit: 0`) | O Windows App SDK e outros mudam muito, e cada pull request gasta uma verificação inteira. Depende dos "security updates" ligados nas configurações do repositório. |

O que fazer quando um chega:

- **De ação:** ler as notas da versão antes de mesclar. A verificação **não exercita o `release.yml`** (ele só roda pelo botão de release), então uma mudança na ação que publica só
  aparece na próxima release.
- **De pacote NuGet:** a verificação fica vermelha de propósito até as listas de licenças serem atualizadas (`THIRD-PARTY-NOTICES.md` e
  `third-party-licenses.json`, teste `ThirdPartyLicensesTests`). Se o pacote for o **Velopack**, atualize também a versão do `vpk` em `ci.yml`, `release.yml`,
  `release.ps1`, `README.md` e `README.pt-BR.md`; o teste `VpkVersionTests` reprova enquanto não forem iguais.
- **Título:** vem em inglês e vira linha das notas da release; ajuste-o, ou ponha o rótulo `ignore-for-release`.

## Verificado e não verificado

- **Verificado nesta máquina:** o YAML lê sem erro; os quatro passos de `run` foram extraídos do próprio arquivo e executados em ordem (compilação do app e dos E2E,
  798 testes, sintaxe dos scripts, ensaio do instalador com a conferência dando OK); o passo de sintaxe falha, com anotação de arquivo e linha, num script
  quebrado.
- **Primeira execução no GitHub (26/11/2026, pelo log do job):** o `setup-dotnet` achou o SDK do `global.json` (10.0.404), o restore e a compilação do app e dos
  quatro projetos E2E passaram num runner limpo (0 erros, os mesmos 10 avisos de sempre) e o teste unitário rodou. Falhou **1 de 798**:
  `ExtensionHostTests.Noise_OnStdout_IsIgnored_AndRepliesWithoutAnIdStillArrive` ("noisy não respondeu em 3000 ms"). Os testes de extensões sobem um
  `powershell.exe` de verdade, e o limite padrão do auxiliar de teste era 3 s; no runner, com os testes em paralelo, não bastou. O limite padrão passou a
  15 s (os testes que são sobre o limite, como o "mute", continuam com o seu). Por isso os passos seguintes (sintaxe dos scripts e ensaio do instalador) **ainda
  não rodaram no GitHub**. A causa é uma inferência (o log mostra o tempo esgotado, não por que o PowerShell demorou); se o teste voltar a falhar com 15 s, o
  problema é outro.
- **Segunda execução no GitHub (26/11/2026): tudo verde, em cerca de 3 min 15 s.** Compilação do app e dos E2E (1 min 14 s a do app), **798 de 798 testes**, sintaxe dos
  scripts e o ensaio do instalador: o `vpk` 1.2.161 foi instalado e achado no `PATH`, o `release.ps1` não acusou licença faltando, gerou o `Setup.exe` de 82 MB e o
  `verify-release.ps1` deu OK ("installer, portable, full package, feed, version and licenses"). Os únicos avisos foram o de assinatura (esperado, o instalador não é
  assinado) e o do GitHub de que `actions/checkout@v4` e `actions/setup-dotnet@v4` ainda usam Node.js 20 (rodam forçados no 24). **Ações atualizadas (26/11/2026):** `actions/checkout@v7`, `actions/setup-dotnet@v6` e `softprops/action-gh-release@v3` (a última só é usada
  no workflow de release), as versões mais novas na data, todas em Node.js 24. As notas de cada versão não trazem mudança que nos afete (o `checkout@v7` só bloqueia o
  `pull_request_target` com fork, que não usamos) e os campos que usamos (`global-json-file`, `fetch-depth`, `files`, `fail_on_unmatched_files`, `generate_release_notes`, `body`,
  `name`, `draft`) continuam existindo. **Falta ver rodar:** o `ci.yml` roda no próprio pull request que traz a mudança; o `release.yml` (principalmente o
  `action-gh-release`, no mesmo dia fixado pelo SHA da `v3.0.4`, que era o commit da `v3`: `docs/LANCAMENTO.md`) só roda numa release; rodou pela primeira vez em 08/12/2026 (`v0.9.29`).
- **Não verificado:** que o instalador gerado no GitHub instala e abre (só foi conferido o que o `verify-release.ps1` confere, não a execução) e a regra de proteção
  barrando um pull request vermelho (o dono marcou "Compilar e testar" como obrigatória em 26/11/2026).
  O ensaio é a mesma parte que o workflow de release usa, então ficou provado no GitHub: restauração, compilação, `setup-dotnet`, `vpk`, `release.ps1` e conferência. O resto (a
  permissão de escrita do `GITHUB_TOKEN` e a criação da release) foi visto na primeira release, `v0.9.29`, em 08/12/2026.
