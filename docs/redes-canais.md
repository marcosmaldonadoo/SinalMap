# Redes próximas e sugestão de canal

Recurso incluído na versão 1.2.1, com verificação em 2026-12-03.

## Usar a tela

A primeira aba, **Redes e canais**, mostra os anúncios de redes Wi-Fi disponíveis no cache do Windows para a interface selecionada automaticamente pelo aplicativo. Alterne entre **2,4 GHz** e **5 GHz**. A aba **Sinal** mantém o gráfico temporal de RSSI; ela é selecionada ao iniciar uma coleta ou abrir um histórico.

O eixo horizontal representa os canais, com espaçamento proporcional à frequência, e o vertical representa RSSI em dBm. A rede conectada recebe destaque ciano e o sufixo **conectada**. As demais cores distinguem redes, sem classificar cobertura. Nomes que se sobrepõem podem ser omitidos no gráfico; a lista abaixo mantém todos os anúncios da banda, ordenados pela conexão atual e pela intensidade do sinal. O gráfico limita a exibição aos 128 anúncios prioritários para conter o custo de desenho.

O contorno usa a largura anunciada nos elementos HT/VHT que foram interpretados. Sem largura válida, aparece apenas um traço vertical no canal observado. Passe o mouse no gráfico ou na linha da tabela para consultar BSSID, fonte, estado do cache e motivos de indisponibilidade. A tabela permite seleção, cópia e rolagem; não é gravada automaticamente.

## Fonte e atualização

- `WlanGetNetworkBssList`, com SSID nulo, retorna o cache BSS completo. A consulta não solicita varredura nem troca de conexão. A documentação da Microsoft descreve a [consulta da lista BSS](https://learn.microsoft.com/en-us/windows/win32/api/wlanapi/nf-wlanapi-wlangetnetworkbsslist).
- RSSI é o `lRssi` do anúncio em cache, sem conversão de qualidade percentual. O canal é **calculado** de `ulChCenterFrequency`; não é apresentado como uma consulta independente do canal. O horário do anúncio usa `ullHostTimestamp`, em FILETIME. Esses campos são definidos em [WLAN_BSS_ENTRY](https://learn.microsoft.com/en-us/windows/win32/api/wlanapi/ns-wlanapi-wlan_bss_entry).
- A leitura do cache ocorre aproximadamente a cada 5 s, em tarefa separada do monitor de RSSI. Ela aproveita a política existente de varreduras do aplicativo, sem acrescentar pedidos de `WlanScan`. A hora exibida identifica a consulta, sem garantir uma nova recepção pelo rádio.
- Anúncios com horário entre 2 s no futuro e 30 s no passado em relação à consulta são considerados recentes. Os demais permanecem identificados como antigos ou sem horário e usam contorno tracejado; não participam da comparação.
- Ao iniciar coleta, abrir histórico ou fechar a janela, a consulta de redes pausa. Respostas canceladas ou de outra interface são descartadas. A análise de canal fica suspensa durante a coleta de 60 s; as varreduras já autorizadas e o aviso de possível impacto no RTT continuam preservados na sessão.
- Falhas mantêm o código nativo quando disponível. Acesso negado não equivale a ausência de redes. O recurso usa o consentimento de localização já exigido pelo Windows; não altera permissões.

São interpretados HT de 20/40 MHz e VHT de 80/160 MHz contíguos, validando os centros e o canal primário. VHT de 160 MHz aceita as codificações contíguas antiga e revisada; a interpretação dos segmentos pode ser conferida na [implementação mac80211 do kernel Linux](https://kernel.googlesource.com/pub/scm/linux/kernel/git/torvalds/linux/+/69050f8d6d075dc01af7a5f2f550a8067510366f/net/mac80211/util.c). A implementação do SinalMap não presume largura para anúncios ausentes, truncados ou incompatíveis. Não interpreta 80+80 MHz, extensões de operação HE/EHT ou a banda de 6 GHz. A largura mostrada é a anunciada em HT/VHT, não uma medição de tráfego nem a taxa negociada com o notebook.

## Como a sugestão funciona

A sugestão é uma comparação heurística para um **canal candidato de 20 MHz**:

1. Usa somente anúncios recentes da banda escolhida e exclui o BSSID conectado. Outros BSSIDs continuam sendo vizinhos, mesmo quando possuem o mesmo SSID.
2. Compara os canais 1, 6 e 11 em 2,4 GHz. Essa seleção segue o plano usual de canais sem sobreposição descrito no [guia de RF da Cisco](https://www.cisco.com/c/en/us/td/docs/wireless/controller/9800/technical-reference/wireless-rf-reference-guide.html). Em 5 GHz, compara 36, 40, 44, 48, 149, 153, 157 e 161, sem sugerir candidatos DFS. Não determina quais canais o roteador ou o domínio regulatório local permitem: confirme a disponibilidade no equipamento.
3. Calcula a interseção entre a faixa candidata e a faixa anunciada de cada vizinho. O peso é `10^((RSSI + 100) / 10) × sobreposição_MHz / 20`; sinais mais fortes contribuem mais. Esse número é relativo e não representa utilização do canal.
4. Apresenta os menores pesos; diferenças de até 5% são tratadas como empate. Quando o canal atual faz parte da comparação e seu peso fica até 25% acima do mínimo, indica mantê-lo para evitar sugerir uma troca por diferença pequena.

Se falta a identidade do ponto conectado, a consulta falha ou não há anúncios recentes, não há sugestão. Também não há sugestão quando qualquer anúncio recente da banda tem RSSI, largura, centro de faixa ou indicação de domínio regulatório incompletos. Mesmo `bInRegDomain` válido não certifica que todos os canais candidatos estejam disponíveis no roteador.

O gráfico representa anúncios Wi-Fi detectados, sem medir tráfego, ruído, ocupação do meio ou fontes de interferência que não sejam Wi-Fi. Poucos anúncios ou ausência na lista não comprovam canal livre. A comparação de 20 MHz não recomenda a largura ideal de uma rede de 40/80/160 MHz. O SinalMap **não modifica o roteador**; a indicação serve para orientar uma avaliação manual seguida de nova medição.

A comparação não identifica quais BSSIDs pertencem ao mesmo rádio físico. Redes virtuais e anúncios ocultos de um mesmo equipamento podem contribuir separadamente para o peso; essa limitação deve ser considerada antes de uma mudança manual.

## Verificação desta implementação

Ambiente: Windows x64, SDK .NET 10.0.404 e runtime .NET 10.0.15. Compilação Release sem avisos/erros e **372 testes simulados aprovados**, sem falhas ou ignorados. A cobertura inclui buffers e elementos de informação malformados, liberação de memória nativa, cancelamento, códigos de erro, anúncios duplicados, largura desconhecida, comparação por potência e sobreposição, troca de banda e pausa para coleta/histórico sem ICMP adicional.

Os componentes WPF foram renderizados por software em áreas de 1800 × 1000, 1280 × 800 e 1000 × 700, com redes fictícias. Foram inspecionadas as duas bandas e as situações de largura ausente, consulta negada e análise pausada, sem erros de binding. Essa verificação de componentes não equivale a percorrer a janela nativa por teclado ou redimensioná-la fisicamente.

Uma leitura direta do cache no adaptador real retornou anúncios com RSSI/frequência e larguras HT/VHT decodificadas. Uma combinação HT não suportada foi mantida indisponível com motivo. Essa inspeção não enviou ICMP nem solicitou varreduras; não é uma coleta física de 60 s nem valida a qualidade de uma sugestão após trocar o canal. Identificadores reais e resultados locais não entram no controle de versão. Permanecem pendentes testes físicos após mudança manual de canal, outros drivers e cenários DFS/6 GHz.

O executável único de desenvolvimento também foi aberto no Windows, em modo gráfico padrão. A inspeção nativa confirmou a alternância entre 2,4/5 GHz, a lista de anúncios e as consultas periódicas do cache. A banda de 5 GHz apresentou candidatos; a de 2,4 GHz suspendeu a sugestão por dados incompletos. A aba **Sinal** continuou recebendo leituras. Essa inspeção usou apenas o monitor, com a política existente de varreduras, sem iniciar coleta ICMP ou salvar dados. O redimensionamento físico e o percurso completo por teclado não foram exercitados.

Os formatos do JSON de coleta e do projeto de planta permanecem os mesmos. O console não ganhou consulta periódica de redes nem varreduras. Executáveis e imagens de desenvolvimento ficam em `artifacts/`, fora do controle de versão.
