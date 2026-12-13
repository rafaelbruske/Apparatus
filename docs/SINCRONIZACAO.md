# Sincronização

Levar configurações, snippets, ações e menu Iniciar entre computadores. Começou na Fase 6 ([FASE6.md](FASE6.md)) como uma pasta
com um arquivo importado à mão; desde 13/12/2026 é uma **mesclagem automática** pela pasta. Este documento acompanha a evolução.

## O que o usuário vê

Configurações → Backup e sincronização → **Sincronização entre computadores**.

- **Pasta:** uma pasta que o Google Drive para computador, o OneDrive, o Dropbox ou similar já sincronize, a mesma em todos os
  computadores. As alterações passam de um para o outro sozinhas. "Sincronizar agora" só adianta.
- **Primeira vez:** se a pasta já tem dados de outro computador, nada é aplicado nem gravado até você confirmar **"Combinar"**.
  Snippets e ações dos dois lados são juntados; itens iguais (ou de mesmo nome) viram um só.
- **Alterado nos dois:** o mesmo item mudado em dois computadores sem um ver o outro vira uma pergunta: "Manter o daqui",
  "Usar o de X" ou "Manter os dois". Até você escolher, cada um continua com a sua versão. A escolha vale para os dois.
- **Ações recebidas** que abrem, executam ou digitam algo chegam **desligadas** até "Aprovar neste computador". A aprovação é de
  cada computador; se o que a ação faz mudar, ela volta a pedir.
- **Muitos itens sumiram** (ao menos 5 e mais da metade dos snippets ou das ações): a sincronização para e pergunta se é para
  "Apagar em todos" ou "Trazer de volta", para um banco perdido não apagar os outros.
- **Criptografia (opcional, desligada por padrão):** a mesma senha em todos. Com ela ligada, arquivos sem criptografia na pasta
  são ignorados. Esquecer a senha impede de abrir os arquivos da pasta; os dados de cada computador continuam intactos.
- **Cópias de segurança:** antes de uma alteração recebida mudar ou apagar algo, um backup é gravado em
  `%LocalAppData%\Apparatus\sync-backups` (os 10 últimos). Abra com "Importar backup…".

## Quem vinha do formato anterior

O arquivo único `Apparatus.apparatus` **não é mais lido nem gravado**. Atualize todos os computadores: um atualizado e um antigo
não trocam dados. Cada computador publica o que ele tem ao atualizar, e a mesclagem junta. Se o que você quer só está no arquivo
antigo, use "Importar backup…" nele (a tela lembra enquanto não houver outro computador no formato novo).

## Como funciona

Cada computador grava **só o próprio arquivo**, `ApparatusSync/<identificador>.apsync`, com tudo o que sabe (inclusive o que foi
apagado), e lê os dos outros. Ninguém sobrescreve ninguém, e nenhuma decisão usa data ou relógio.

- **Item:** cada snippet, cada ação, cada ajuste (propriedade de `AppSettings`) e o menu Iniciar inteiro. Assim, ajustes
  diferentes mudados em cada lado convivem; o menu Iniciar mudado nos dois é um conflito só.
- **Versão:** um contador por computador (vetor de versões). Ele diz se uma versão já viu a outra ou se foram feitas em paralelo.
- **Exclusões** ficam registradas para sempre; um computador que passou tempo desligado não ressuscita o que foi apagado.
- **Alterações daqui** são percebidas comparando os dados com o que foi aplicado por último, não por eventos: vale para o que foi
  feito com o programa fechado, por importação de backup etc.
- **Mesmo nome, identificadores diferentes** (os exemplos de cada instalação): se cada lado tem exatamente um com aquele nome que
  o outro não conhece, são o mesmo item; fica o menor identificador, registrado como apelido para todos convergirem.
- **O que não cabe aqui** (gatilho ou atalho já usado neste computador, ação esperando aprovação): a cópia local fica sem aquele
  campo, a tela avisa, e o valor publicado é preservado para os outros.
- **Sem novidade, nada é gravado**, para o programa de nuvem não ficar trocando arquivos.

Ajustes que não viajam: atalho do launcher, iniciar com o Windows, pastas indexadas, pasta de sincronização, origem das
atualizações, histórico da área de transferência, menu Iniciar ligado, extensões ligadas e o assistente (ligado e endereço).
Chaves de API, tokens e o histórico da área de transferência nunca entram.

## Formato criptografado (`BackupCipher`)

`"APPENC" | versão | derivação | iterações | sal (16) | nonce (12) | conteúdo cifrado | selo (16)`

- AES-256-GCM; chave derivada da senha com PBKDF2-SHA256, 600.000 iterações (o número vai no arquivo, para poder aumentar).
- O cabeçalho é autenticado junto: alterar qualquer byte é percebido. Nonce novo a cada gravação. Mínimo de 8 caracteres.
- A senha fica em `sync.key` (pasta local), protegida pelo DPAPI do usuário do Windows. Não entra em `settings.json`, no backup
  nem na pasta. Isso protege contra outro usuário e cópia dos arquivos, não contra um programa rodando como você.
- Protege o **conteúdo**: não esconde que os arquivos existem, seu tamanho ou a hora, nem impede apagá-los. Recolocar uma versão
  antiga de um arquivo não desfaz nada (os vetores de versão mostram que é antiga). O serviço de nuvem pode guardar versões
  legíveis gravadas antes de a senha existir.
- O backup exportado à mão e as cópias de segurança locais **não** são criptografados.

## Arquitetura

```
Core    Sync/SyncModel.cs        itens, vetor de versões, conflitos, relatório
        Sync/SyncPayload.cs      comparar conteúdos
        Sync/SyncLocalData.cs    os dados deste computador como itens, e de volta (aprovação, gatilhos)
        Sync/SyncMerge.cs        as regras: o que mudou aqui, o que veio, conflitos e escolhas
        Sync/SyncState.cs        o que este computador lembra (sync-merge.json, local)
        Sync/SyncEngine.cs       ler e gravar a pasta, criptografia, ordem das etapas
        Backup/BackupCipher.cs   formato criptografado
        Backup/SyncPasswordStore.cs  a senha neste computador
App     SyncService.cs           temporizadores, observador da pasta, cópias de segurança e avisos
        SettingsView.Backup.cs   o cartão e as janelas
```

O programa sincroniza 8 s depois de abrir, 5 s depois de uma alteração, quando um arquivo da pasta muda e a cada 2 minutos.

## Verificação (13/12/2026)

- **Unitários** (`SyncEngineTests`, dois e três computadores simulados numa pasta temporária): combinar, alterações e exclusões,
  conflitos e as três escolhas, apagar contra alterar, ajustes, gatilho ocupado, aprovação, fixados com numeração diferente,
  sumiço em massa, item que não dá para aplicar, arquivo antigo recolocado ou danificado e a criptografia.
- **Na tela, dois perfis isolados no mesmo computador, por automação de interface:** combinar, conflito de snippet ("Usar o de"),
  aprovação de ação, a volta das alterações, nenhuma regravação ao reabrir; definir a senha num e digitá-la no outro.
- **Não verificado:** dois computadores de verdade e uma pasta real do Drive/OneDrive/Dropbox (arquivos chegando aos poucos,
  cópias "em conflito" do próprio provedor); os botões "Manter o daqui", "Manter os dois", "Trazer de volta" e "Apagar em todos"
  na tela; escolher a pasta pela janela; os avisos na área de notificação; "Trocar" e "Desligar" a senha na tela;
  `Apparatus.E2E.Start --sync` (exige fechar o Apparatus instalado).

## Limitações conhecidas

- Se o programa de nuvem ainda não tiver baixado os arquivos quando a pasta for escolhida, ela parece vazia e a combinação
  acontece depois sem perguntar (com conflitos e cópia de segurança valendo do mesmo jeito).
- O menu Iniciar é um item só; não há mesclagem fixado a fixado. Um fixado de uma ação que não está neste computador fica de
  fora, e mexer no menu aqui publica o menu sem ele.
- O conflito de um ajuste mostra o nome interno dele.
- Um computador que sai do grupo deixa o arquivo na pasta; pode apagá-lo à mão.

## O que falta

1. Testar com computadores e nuvem de verdade.
2. **Google Drive** direto (OAuth no navegador com PKCE, pasta própria do aplicativo), sem depender do programa do Google.
3. **WebDAV ou OneDrive.**
