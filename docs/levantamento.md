# Levantamento de sinal na planta

## Em campo

1. Conecte o notebook ao Wi-Fi que será avaliado e abra **Site survey · Planta**. Confira a rede no cabeçalho. Use **Conexão** para escolher entre os adaptadores conectados ou pressione F5 para atualizar a lista.
2. Importe uma imagem PNG ou JPEG ou abra um projeto. Marque o roteador e crie os pontos com nomes fáceis de encontrar. A posição do roteador é manual. Se a foto estiver de lado, use **Girar** para ajustar a visualização com as marcações.
3. Escolha a meta de RSSI médio da visita. Há três referências, −60, −67 e −70 dBm. A opção inicial de −67 dBm é ajustável e não representa garantia de desempenho.
4. Vá até o ponto selecionado e mantenha o notebook na mesma posição e orientação. Use **Medir sinal** (Ctrl+M) e aguarde dez leituras. Acompanhe o contador na faixa superior. Esc cancela sem sobrescrever a última medição válida.
5. Use **Próximo** (Ctrl+N) para selecionar outro local pendente seguindo a ordem do roteiro. O comando percorre toda a planta, inclusive os pontos ocultos por filtros. A próxima medição depende de um novo comando no local.
6. Use **Revisar** para selecionar o ponto mais fraco abaixo da meta. O filtro ordena médias da menor para a maior, salvo se você ativar A–Z. Repita a medição para conferir uma mudança. Ajustar a meta recalcula a classificação sem medir novamente. Ative **Filtrar mapa** para aplicar à planta a busca e o filtro da lista.

## Comparar antes e depois de um ajuste

1. Meça os pontos e abra **Resumo**. Selecione **Definir referência** para capturar as médias e as leituras válidas.
2. Ajuste a rede, volte à planta e use **Próximo** para revisitar os locais. Mantenha a posição e a orientação do notebook ao repetir a medição.
3. Abra o resumo para conferir as médias, a situação e a diferença em dB. Selecione uma linha para ver SSID, BSSID, canal disponível e fonte de RSSI. Em **Leituras de RSSI**, compare as dez consultas de cada rodada na mesma escala.
4. Use **Localizar ponto na planta** para voltar a um local. Na planta, escolha **RSSI**, **Meta** ou **Diferença** no controle ao lado do zoom. A vista **Diferença** colore os pontos com pares comparáveis e identifica os demais pela condição exibida no marcador.
5. Use **Atualizar referência** para substituir a referência pelas medições válidas mais recentes antes de outro ajuste.

Um par é comparável quando a posição do ponto, o adaptador, a rede, o BSSID, o canal retornado, a frequência retornada e a fonte de RSSI coincidem. O resumo exibe as duas médias quando a conexão ou a posição do ponto mudou e deixa a diferença vazia. Uma mudança na posição desenhada do roteador invalida a leitura atual até medir de novo. Após a repetição, a diferença usa o mesmo ponto e o contexto medido.

Use **Marcar vários** para criar pontos seguidos com um clique por local e Esc para terminar. Os comandos **Antes** e **Depois** nos detalhes ajustam a ordem da visita. Também funcionam com Alt+↑ e Alt+↓.

O botão **Remover** nos detalhes exclui pontos e medições temporárias após confirmação. Pontos com coletas históricas vinculadas ficam protegidos.

## Consultar os canais observados no ponto

No resumo, selecione um ponto e abra **Canais no ponto**. A aba mostra os anúncios da medição atual em 2,4 e 5 GHz. São usados apenas os anúncios cujo horário de recepção vai do início da medição até a última consulta válida ao cache naquele intervalo. O campo de horário é definido pela API WLAN do Windows. [Microsoft Learn — WLAN_BSS_ENTRY](https://learn.microsoft.com/pt-br/windows/win32/api/wlanapi/ns-wlanapi-wlan_bss_entry)

A lista preserva RSSI, canal e largura anunciada quando disponíveis. Ela mostra até 128 anúncios, com a rede conectada primeiro e os demais em ordem de potência. Estes valores descrevem os anúncios recebidos. Para avaliar ocupação, tráfego ou interferência, são necessárias medições próprias.

## Observar trocas de AP no percurso

Abra **Trocas de AP** na planta e selecione **Iniciar percurso**. Caminhe entre os locais e encerre o percurso ao voltar. A lista usa as consultas do monitor Wi-Fi e mostra o canal e o RSSI quando disponíveis. Registra conexão inicial, troca de BSSID na mesma rede, mudança de rede, interrupção e retomada.

O tempo começa na primeira consulta do percurso. Ao perder a identificação da conexão ou passar mais de três segundos entre consultas, o aplicativo distingue a retomada de uma troca contínua de AP. O registro representa as transições observáveis pela cadência do monitor. Trocas entre consultas podem passar despercebidas. Se a coleta do monitor pausar ou o adaptador mudar, o percurso é encerrado. Os eventos mais recentes, até 500, ficam na memória enquanto o projeto estiver aberto.

## Interpretação

O valor no cabeçalho acompanha o monitor. Durante a medição, a etiqueta ativa mostra RSSI instantâneo. No fim, a planta mostra a média aritmética em dBm de dez consultas novas ao Windows. Os detalhes incluem extremos, rede, BSSID e canal quando disponível. As consultas ocorrem aproximadamente uma vez por segundo, com pedidos de varredura a cada cinco segundos no monitor. O driver pode repetir valores. Dez consultas não garantem dez atualizações independentes do rádio.

A tentativa é interrompida se faltar RSSI nativo válido, se a identificação da rede ou do AP estiver ausente, se mudar a interface, rede, BSSID, canal, frequência informada pelo cache ou fonte do RSSI, ou se o prazo de 18 segundos expirar. Uma nova tentativa começa do zero. Na ficha do ponto, a diferença em dB compara as duas últimas medições locais com as mesmas marcações e contexto compatível. Um valor positivo indica aumento do sinal. Mover o ponto ou o roteador deixa o resultado anterior fora da contagem enquanto as posições divergirem.

A barra conta os pontos com medição local na rodada atual. Ao definir a referência, a barra reinicia para acompanhar a rodada seguinte. A meta considera a média antes do arredondamento e inclui valores iguais ao limite. As cores da legenda usam faixas fixas. Os pontos podem ser atendidos por APs diferentes. Confira os detalhes de rede antes de comparar locais. A contagem de pontos não representa porcentagem de área coberta.

A medição mais recente desta sessão tem prioridade na planta sobre os vínculos históricos. Ao medir com o monitor pausado, a tela principal volta ao modo ao vivo.

**Resultados novos ficam apenas na sessão.** Salvar o projeto conserva imagem, marcações e vínculos históricos. Trocar ou reabrir o projeto, descartar alterações ao sair da planta ou encerrar o aplicativo pode apagar as medições temporárias. Não há gravação automática dos resultados.

## Verificação

A compilação Release e 394 testes automatizados passaram em Windows x64, build 26300, com SDK .NET 10.0.405. A inspeção do layout usou uma planta fictícia e adaptador simulado. Uma execução estacionária com a API Native Wi-Fi completou dez leituras no mesmo contexto de conexão. A consulta ao cache retornou 20 anúncios com horário dentro do intervalo.

## Verificação em campo pendente

- Medir dois pontos em condições diferentes e repetir o primeiro sem mudar a orientação. Conferir rede e AP, faixa de valores e diferença entre tentativas.
- Cancelar durante a repetição e verificar se a média anterior permanece.
- Conferir a interrupção durante troca de AP ou desconexão observada pelo monitor.
- Verificar o uso sem acesso à internet com o Wi-Fi conectado.
- Salvar e reabrir uma cópia de projeto de teste. Conferir marcações e vínculos históricos preservados, sem resultados novos.
