# SinalMap

<p align="center">
  <img src="docs/assets/sinalmap-symbol.png" alt="Símbolo do SinalMap: marcador com grade de mapa e ondas Wi-Fi" width="90">
  <img src="docs/assets/sinalmap-logo.png" alt="SinalMap — Diagnóstico de Wi-Fi" width="420">
</p>

A marca combina o símbolo de localização e Wi-Fi com o logotipo **SinalMap — Diagnóstico de Wi-Fi**. A [atualização da identidade visual](docs/identidade-visual.md) aplica o azul da marca à interface e incorpora o símbolo ao ícone do executável. Essa identidade visual integra a versão 1.2.2.

**SinalMap 1.3.0** — aplicativo open source de site survey Wi-Fi para Windows. Inclui monitoramento ao vivo, medições de RSSI por ponto na planta, comparação entre rodadas e console para coleta ICMP.

A documentação do projeto é mantida em **português brasileiro**. A versão em inglês será preparada em uma etapa futura.

O objetivo é inspecionar os dados fornecidos pelo Windows e pelos drivers sem inventar medições. A janela acompanha o sinal, mostra os valores medidos nas posições marcadas e abre coletas históricas. As cores representam a potência observada em cada ponto.

## Levantamento na planta

Abra **Site survey · Planta**, importe uma imagem ou abra o projeto. Marque o roteador e os locais que precisam de verificação. Vá até cada ponto e use **Medir sinal** (Ctrl+M). O monitor fornece dez novas leituras de RSSI, sem teste de internet, ICMP ou gravação. Esc cancela e Ctrl+N seleciona o próximo ponto pendente.

A meta inicial de −67 dBm é uma referência ajustável. O painel mostra o progresso e permite revisar primeiro os pontos com menor média. Em **Resumo**, defina uma referência e compare a rodada seguinte ponto a ponto. As vistas **Meta** e **Diferença** aplicam essas leituras à planta. Consulte o [guia do levantamento em campo](docs/levantamento.md) para interpretar os resultados e testar o fluxo.

Use **Abrir coleta** para consultar JSONs históricos, inclusive arquivos do teste experimental de internet. O console continua disponível para coletas ICMP.

## Baixar e abrir no Windows

Baixe **[SinalMap-v1.3.0-win-x64.exe](https://github.com/marcosmaldonadoo/SinalMap/releases/download/v1.3.0/SinalMap-v1.3.0-win-x64.exe)** na [release v1.3.0](https://github.com/marcosmaldonadoo/SinalMap/releases/tag/v1.3.0) e abra o arquivo. A aplicação gráfica é um executável único e portátil, com .NET incluído; não exige extrair um ZIP, manter DLLs ao lado ou instalar SDK/runtime separadamente.

O pacote **SinalMap-Console-v1.3.0-win-x64.zip** contém a ferramenta de linha de comando e deve ser extraído antes do uso. Os downloads são para Windows x64, sem assinatura digital. Consulte os [passos de uso](docs/como-executar.md), as [notas da versão](docs/releases/v1.3.0.md) e o [guia de campo](docs/levantamento.md).

A primeira aba **Redes e canais** mostra anúncios próximos em 2,4/5 GHz e uma sugestão informativa de canal. Consulte as [fontes, critérios e limites da comparação](docs/redes-canais.md).

O tema escuro está disponível nas telas de monitoramento, análise e levantamento.

## Pré-requisitos

- SDK **.NET 10** estável. `global.json` aceita versões estáveis da linha 10.0 a partir de 10.0.100.
- Windows com adaptador Wi-Fi conectado, driver instalado e serviço **WLAN AutoConfig / WlanSvc** em execução para a coleta real. O alvo inicial de validação é Windows 11 x64.
- Permissão de localização quando exigida pelo Windows para consultar SSID/BSSID. `ERROR_ACCESS_DENIED` é registrado com orientação; executar como administrador não substitui consentimento.
- Um **IPv4 de destino autorizado** para a coleta com ICMP, preferencialmente o gateway dessa rede. Informe o endereço no console com `--target`. A janela de levantamento usa consultas Wi-Fi locais.

Domain, Application, Presentation e os testes simulados também compilam em Linux. O console recusa coleta nativa fora do Windows; WPF executa somente em Windows. A infraestrutura usa `net10.0` com verificação de plataforma em execução para permitir testar o código de adaptação sem carregar DLLs do Windows.

## Compilar e testar

```powershell
git clone https://github.com/marcosmaldonadoo/SinalMap.git
cd SinalMap
dotnet restore SinalMap.sln
dotnet build SinalMap.sln -c Release --no-restore
dotnet test SinalMap.sln -c Release --no-build --no-restore
```

No Linux, restaure, compile e teste `tests/SinalMap.Tests/SinalMap.Tests.csproj` em vez da solução completa. Esse projeto inclui as dependências compartilhadas e o console, sem WPF. O CI distingue esses alvos.

As dependências externas são usadas somente pelo projeto de testes: xUnit e Microsoft.NET.Test.Sdk. Os executáveis usam .NET, WPF e as APIs do Windows, sem biblioteca externa de MVVM.

Para preparar o executável único, o ZIP do console e os hashes SHA-256 no Windows:

```powershell
./scripts/Publish-Release.ps1
```

Os downloads ficam em `artifacts/releases/1.3.0/`, fora do controle de versão. O script verifica que a publicação WPF produziu somente um `.exe`, sem arquivos de suporte externos, e recusa sobrescrever downloads existentes; use `-ArtifactRoot` para gerar em outra pasta. O perfil `src/SinalMap.Desktop.Wpf/Properties/PublishProfiles/Portable-win-x64.pubxml` usa publicação autocontida, bibliotecas nativas incluídas, compressão e nenhuma remoção de código por trimming. O CI também verifica essa distribuição no Windows.

## Janela gráfica a partir do código

```powershell
dotnet run --project src/SinalMap.Desktop.Wpf -c Release
```

**Redes e canais** mostra anúncios em cache. **Sinal** acompanha até 60 leituras recentes de RSSI em dBm. Passe o mouse sobre o gráfico ou use as setas com o gráfico em foco para inspecionar as leituras. O monitor solicita varreduras a cada 5 s e identifica as ocorrências em **Detalhes e diagnóstico**.

**Site survey · Planta** abre o levantamento. Use **Conexão** para selecionar um adaptador quando houver mais de um conectado. O projeto `*.sinalmap-planta.json` salva a imagem, as marcações e os vínculos históricos. As medições da rodada atual ficam em memória. Consulte o [guia de campo](docs/levantamento.md).

**Abrir coleta** (Ctrl+O) abre um arquivo já gravado. **Ao vivo** (Ctrl+L) volta ao monitor. F5 atualiza a lista de interfaces. Se a janela ficar branca por uma falha de aceleração gráfica, use a opção `--software-rendering` descrita no [guia de execução](docs/como-executar.md).

## Console no Windows

```powershell
# 1. Consultar GUIDs e estados das interfaces Wi-Fi.
dotnet run --project src/SinalMap.Console.Probe -c Release -- --list

# 2. Usar o IPv4 real do gateway ou de outro destino autorizado nessa rede.
# 192.168.10.1 é apenas um exemplo, não é descoberto nem escolhido pelo programa.
dotnet run --project src/SinalMap.Console.Probe -c Release -- --target 192.168.10.1

# 3. Com mais de uma interface Wi-Fi conectada, informar o GUID exibido por --list.
dotnet run --project src/SinalMap.Console.Probe -c Release -- --target 192.168.10.1 --interface "GUID-EXIBIDO-NA-LISTAGEM" --output results/ponto-01.json
```

A sessão tem **60 posições planejadas**, em `t=0, 1, …, 59 s`, dentro de uma janela de 60 s. O timeout ICMP é de 800 ms. Atraso de início superior a 250 ms descarta aquela posição; não são disparados pacotes em rajada para compensá-la. O sistema operacional não oferece garantia de tempo real.

O JSON é salvo em `results/` por padrão. `Ctrl+C` cancela a aquisição, aguarda as operações gerenciadas e salva a sessão parcial. Posições não iniciadas ficam identificadas. Um arquivo existente nunca é sobrescrito. O encerramento forçado do processo ou uma falha de disco pode impedir a gravação; não há recuperação de sessão após queda nesta fase.

Códigos de saída: `0` sessão concluída com alguma leitura Wi-Fi válida; `1` falha de inicialização ou gravação; `2` argumentos/plataforma inválidos; `3` JSON salvo, mas nenhuma leitura Wi-Fi conectada válida; `130` cancelamento. Timeout ICMP é uma observação, não um erro fatal do programa. O código `0` não significa que a rede está saudável.

## Analisar uma coleta salva

```powershell
dotnet run --project src/SinalMap.Console.Probe -c Release -- --analyze results/ponto-01.json
```

O resumo local informa posições, resultados ICMP, estatísticas de RTT/RSSI, disponibilidade das métricas, fontes e ocorrências, sem exibir os identificadores da rede. Também indica variações e informações indeterminadas do contexto registrado, para ajudar a interpretar médias globais que podem reunir redes, APs ou condições de medição diferentes. Funciona também em Linux e preserva o JSON original. Consulte os [critérios, limites e códigos de saída da análise](docs/analise-local.md). O resumo auxilia a inspeção e não substitui a validação em hardware.

Para comparar duas coletas salvas:

```powershell
dotnet run --project src/SinalMap.Console.Probe -c Release -- --compare results/ponto-a.json results/ponto-b.json
```

O relatório mostra os dois resumos e a compatibilidade dos contextos registrados. Diferenças **B − A** de média de RTT/RSSI são calculadas somente quando seus requisitos são atendidos, sem presumir identidades ou valores ausentes. Consulte o [guia de comparação](docs/comparacao-coletas.md), incluindo os limites para interpretar mudanças de local.

## O que é registrado

| Campo | Origem / significado |
|---|---|
| Interface | GUID, descrição e estado de `WlanEnumInterfaces` |
| SSID e BSSID | `WlanQueryInterface(current_connection)`; SSID preservado também em hexadecimal, sem assumir que todos os SSIDs são UTF-8 |
| RSSI, em dBm | `WlanQueryInterface(rssi)`; em falha compatível, tentar `realtime_connection_quality` somente para conexão não MLO de enlace único. A fonte é registrada; não converter qualidade percentual |
| Canal | `WlanQueryInterface(channel_number)`; não inferido da frequência |
| Frequência, em kHz | Entrada **em cache** de `WlanGetNetworkBssList`, com correspondência de SSID em bytes, BSSID e tipo BSS |
| Idade da informação BSS | Timestamp de recepção fornecido pelo driver, em FILETIME bruto; não representa o horário da consulta atual |
| Tempo | UTC observado e ticks monotônicos; a frequência do relógio está no cabeçalho da sessão |
| ICMP | Invocação/conclusão, status, RTT somente em sucesso e erro separado; `0 ms` pode ser um RTT legítimo |
| Rota | Índice IPv4 do adaptador selecionado e índice escolhido por `GetBestInterfaceEx` antes do envio |
| Mudanças de BSSID | Mudanças observadas entre amostras, com indicação de lacunas e de SSID diferente |

Cada campo opcional sem suporte permanece **`null`**, com motivo em `issues`. Não há medições geradas ou modo de demonstração no executável. Dados sintéticos existem exclusivamente nos testes.

A tabela acima descreve os campos da coleta. A aba **Redes e canais** usa uma consulta separada do cache BSS: seu canal é calculado da frequência e sua largura é a anunciada nos elementos HT/VHT suportados. Esses anúncios não são gravados no JSON de coleta ou no projeto de planta.

O console informa separadamente quantas posições têm RSSI, canal e frequência disponíveis. **Uma leitura da conexão Wi-Fi não garante que todos esses campos foram obtidos.** Se a primeira consulta de RSSI falhar e a alternativa funcionar, o erro original permanece em `issues` e `rssiSource` identifica a consulta que forneceu o valor. Se ambas falharem, RSSI e fonte ficam nulos.

Antes de cada ping, a rota deve apontar para o adaptador Wi-Fi selecionado. Caso contrário, o envio é bloqueado e registrado como `RouteRejected`. A verificação não fixa a rota: uma mudança entre a checagem e o envio ainda é possível. `SendAttempted=true` indica chamada à API, não captura de um pacote no rádio; `null` indica que um adaptador lançou uma exceção e não confirmou se tentou enviar.

## Estrutura

- `src/SinalMap.Domain`: modelos de observação, sessão, erros e mudanças de BSSID.
- `src/SinalMap.Application`: interfaces de coleta/ICMP/relógio/persistência e agendamento.
- `src/SinalMap.Infrastructure.Windows`: P/Invoke, recursos nativos seguros, coleta Windows, ICMP e JSON.
- `src/SinalMap.Console.Probe`: composição e argumentos do console.
- `src/SinalMap.Presentation`: estado da operação, comandos e projeção dos resultados, sem controles WPF.
- `src/SinalMap.Desktop.Wpf`: janela Windows, bindings, diálogos locais e composição.
- `tests/SinalMap.Tests`: simulações, agendamento, serialização, ABI e propriedade dos buffers/handles.

Leia o [plano da Fase 0](docs/phase-0-plan.md), as [limitações e APIs](docs/api-and-limitations.md) e o [roteiro de validação no Windows](docs/windows-validation.md).

## Estado da validação

A validação automatizada usa adaptadores simulados. Uma [coleta básica real de 60 s foi examinada e aprovada no MediaTek Wi-Fi 6 MT7921](docs/validacao-coleta-estavel.md), com RSSI, canal, frequência em cache e ICMP registrados sem erros. Nessa execução, o RSSI veio da consulta principal; a alternativa não foi utilizada.

Uma [rodada manual complementar](docs/validacao-manual-complementar.md) forneceu resumos de comparação entre locais, cancelamento com salvamento parcial, desconexão e reconexão. O cancelamento terminou com código 130, e a sessão de reconexão terminou conectada após a interrupção relatada. Os JSONs dessa rodada permaneceram locais e não foram examinados integralmente nesta análise. O RSSI foi constante nas duas sessões comparadas e variou em outras execuções; sua resposta à distância e precisão continuam inconclusivas.

O teste de localização negada também foi relatado: 57 posições com código 5, uma leitura com timeout e duas com monitor ocupado, sem métricas Wi-Fi registradas. A sessão foi salva e analisada, com código de saída 3. Essa indisponibilidade por permissão não determina se um campo é suportado pelo driver.

A rota pela Ethernet foi rejeitada nas 60 posições, com índices diferentes e `sendAttempted=false`, mantendo 60 leituras Wi-Fi. O ambiente foi identificado como Windows 11 Pro e MediaTek MT7921 com driver 3.5.0.1349. Esses resultados descrevem o perfil testado, sem certificar precisão de RSSI ou compatibilidade universal de drivers.

O [parecer da Fase 0](docs/parecer-fase-0.md) consolida as evidências e os limites aceitos pelo responsável em 2026-10-20 para a continuação técnica. A [inspeção do sinal ao vivo](docs/sinal-ao-vivo.md) também registrou seis valores da alternativa RSSI no perfil MediaTek, preservando os erros da consulta principal. Campos sem suporte, MLO, roaming e túneis específicos permanecem sem validação física. A [proposta de janela WPF](docs/proposta-fase-1-wpf.md) teve seu escopo aprovado; o [roteiro WPF](docs/validacao-wpf.md) registra as verificações do piloto. O [roteiro no Windows](docs/windows-validation.md) preserva as pendências da coleta.

## Privacidade e licença

Nenhuma telemetria, serviço remoto ou envio de resultados é implementado. Os únicos pacotes de teste são ICMP para o destino escolhido; a compilação/restauração pode acessar o NuGet. SSID, BSSID, GUID de interface e IP do destino permanecem no JSON local. `results/` está no `.gitignore`; revise arquivos antes de compartilhá-los.

[Licença MIT em português](docs/licenca-mit-pt-br.md), com o [texto padronizado da licença](LICENSE) preservado no repositório.
