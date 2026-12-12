# Tema escuro compartilhado

Revisão local de 2026-12-12, solicitada a partir da referência visual de sinal ao vivo. Ainda não integra uma nova release. A referência orienta a composição; nomes de rede, endereços, horários e medições da imagem não são copiados para o aplicativo.

## Telas e controles

O tema alcança sinal, redes e canais, resumo, amostras, contexto, ocorrências, planta e confirmações de salvamento ou descarte. Cabeçalho e lateral usam azul-marinho, com painéis elevados, navegação sublinhada e ações azuis. Campos, tabelas, listas, barras de rolagem, caixas de seleção, menus e dicas usam recursos compartilhados.

A rede conectada ocupa um cartão fixo no topo da lateral, separado da rolagem da configuração. Coleta, cancelamento e recuperação de resultado pendente permanecem acessíveis no rodapé da lateral. Espaçamentos e margens preservam a separação entre os cartões mesmo em janelas menores. A sessão continua sendo de **60 segundos**; a referência de 30/120 segundos não acrescenta durações ao coletor.

A marca no cabeçalho combina o símbolo existente com texto legível em branco e azul. O ícone incorporado ao executável é preservado. A foto da planta mantém sua própria aparência; o tema altera a moldura, os controles e as anotações, sem recolorir a imagem importada. O texto das etiquetas de medição escolhe contraste claro ou escuro conforme a cor do resultado.

| Recurso | Cor |
|---|---|
| Fundo principal | `#081126` |
| Cabeçalho e lateral | `#0D1733` |
| Painéis | `#111E40` |
| Texto principal | `#F5F7FF` |
| Texto secundário | `#A2B3D6` |
| Ação principal | `#226AF1` |
| Destaques e seleção | `#72AAFF` |

No Windows 11 compatível, a moldura das janelas do aplicativo recebe cores do tema por `DwmSetWindowAttribute`, usando os [atributos documentados pela Microsoft](https://learn.microsoft.com/en-us/windows/win32/api/dwmapi/ne-dwmapi-dwmwindowattribute). Não há alteração do tema ou das configurações do Windows. Seletores nativos de arquivos/pastas e a confirmação nativa de substituição de arquivo continuam seguindo a aparência do sistema.

## Gateway e salvamento após o teste

Por solicitação do responsável em 2026-12-12, a janela usa somente o gateway IPv4 da interface Wi-Fi selecionada. O endereço é exibido sem campo de edição e reconsultado antes da aquisição. Sem um gateway único e válido, o teste não começa e a tela orienta atualizar a conexão; não há endereço alternativo. A fonte é a configuração da interface retornada pelo Windows: em uma rede com DHCP, é o gateway configurado nessa conexão, sem comprovar a origem da opção DHCP. As validações de rota e destino do coletor continuam vigentes. O console mantém seu destino explícito.

A pasta de resultados é escolhida depois de concluir ou cancelar a medição. O resultado já está em memória quando o seletor é aberto. Cada salvamento gera um nome JSON exclusivo, sem sobrescrever arquivos. A pasta anterior serve apenas de localização inicial. Cancelar o seletor ou falhar ao gravar mantém a sessão e bloqueia nova coleta, abertura de histórico e fechamento. **Escolher onde salvar…** reabre o seletor; o descarte exige confirmação. Fechar durante uma aquisição solicita cancelamento e permite escolher a pasta para a sessão parcial antes de sair.

Na planta, o seletor pertence à janela ativa. O vínculo com o ponto só é criado após salvar o JSON. Cancelar a escolha mantém o ponto original pendente; uma tentativa posterior salva e vincula a mesma sessão, sem medir novamente. Os formatos dos arquivos permanecem iguais.

## Leitura do sinal

O cartão principal reúne a última leitura válida, a régua de intensidade e mínimo, média e máximo da janela atual. A média aritmética e a variação usam somente posições com RSSI válido; valores ausentes não viram zero. Sem dados, a média permanece indisponível. A variação exige ao menos duas leituras e informa apenas a diferença entre extremos, sem concluir que a conexão está estável.

O gráfico preserva lacunas e mudanças de contexto. As faixas numéricas ao fundo são referências visuais de RSSI, sem estimar velocidade, interferência ou qualidade de aplicações. A régua usa o valor real e fica sem marcador quando ele falta.

- **Escala ajustada:** aproxima o eixo vertical das leituras exibidas, incluindo margem. Desativada, usa a faixa completa usual e se amplia para comportar valores fora dela.
- **Congelar gráfico:** preserva uma cópia dos pontos exibidos. O monitor, o visor atual, as estatísticas e uma coleta em andamento continuam funcionando; a tela informa essa condição. Descongelar apresenta os pontos mais recentes. Trocar de histórico ou reiniciar a janela de observação limpa o congelamento.
- Mouse e teclado continuam permitindo inspecionar os pontos. As confirmações usam janelas modais WPF, com cancelar como opção padrão; fechar a janela não confirma descarte ou salvamento.

## Verificação

Ambiente: Windows x64, SDK .NET 10.0.405 e runtime .NET 10.0.16. Compilação Release e **379 testes simulados aprovados**, incluindo média/variação com dados ausentes, descarte de leituras antigas, atualização do gateway antes do teste, gateway ausente, cancelamento da escolha da pasta, sessão parcial ao fechar e vínculo posterior na planta.

Renderização dos componentes em 1800 × 1000, 1360 × 860, 1280 × 800 e 1000 × 700, com redes e plantas fictícias. A inspeção cobriu todas as abas, dados ausentes, consulta negada, destino inválido, seleção, filtros, zoom, resultados e coleta simulada na planta, sem erros de binding. As verificações locais do gráfico confirmaram congelamento sem bloquear o visor, retomada e limpeza ao trocar o histórico. O verificador das confirmações exercitou salvar, descartar, cancelar e fechar, sem agir sobre dados reais.

Não houve coleta física de 60 segundos ou avaliação de precisão do rádio nesta revisão. O percurso completo por teclado e a aparência de seletores nativos dependem da conferência no ambiente do usuário. Ferramentas, capturas e resultados fictícios permanecem em `artifacts/`, fora do controle de versão. A skill de design continua sendo usada somente no desenvolvimento local.
