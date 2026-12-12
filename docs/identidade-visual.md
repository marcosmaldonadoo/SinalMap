# Identidade visual do SinalMap

Revisão de 2026-12-12, incluída na release 1.2.2 como ajuste de design. O responsável forneceu a nova arte com símbolo e logotipo e solicitou sua aplicação na janela, no executável e na paleta da interface.

## Arquivos da marca

- [Símbolo em PNG transparente](assets/sinalmap-symbol.png): marcador com grade de mapa, círculo central e ondas Wi-Fi, preservando a combinação de azul, ciano e verde da arte fornecida.
- [Logotipo em PNG transparente](assets/sinalmap-logo.png): **SinalMap**, com **Sinal** em azul-marinho e **Map** em azul, acompanhado de **DIAGNÓSTICO DE WI-FI**.
- [Ícone do Windows](assets/sinalmap-icon.ico): símbolo em 32 bits com transparência, nos tamanhos de 16, 20, 24, 32, 40, 48, 64, 128 e 256 pixels. O logotipo por extenso fica no cabeçalho, para preservar a legibilidade do ícone em tamanhos pequenos.

Os PNGs foram preparados a partir da arte fornecida com a ferramenta de imagem, separando símbolo e logotipo e removendo o quadro de apresentação. O ICO deriva do símbolo e reúne os tamanhos usados pelo Windows. Os arquivos finais ficam no repositório; as ferramentas e as prévias locais de desenvolvimento permanecem em `artifacts/`, fora do controle de versão.

## Aplicação na interface

O cabeçalho principal usa símbolo e logotipo, com proporções preservadas e escala de imagem de alta qualidade. O projeto WPF define `ApplicationIcon` para incorporar o ICO como recurso Win32 do executável. As janelas principal e da planta também definem `Window.Icon`, usando o recurso empacotado na aplicação. A distribuição portátil inclui esses recursos no próprio executável.

A paleta é centralizada em `src/SinalMap.Desktop.Wpf/Themes/MeasurementTokens.xaml`. A tabela abaixo registra a publicação clara da v1.2.2; a revisão seguinte usa o [tema escuro compartilhado](tema-escuro.md).

| Uso | Cor |
|---|---|
| Azul da marca, ações e foco | `#0062FF` |
| Azul-marinho da marca e texto principal | `#0B102A` |
| Fundo da janela | `#F4F7FD` |
| Realce de seleção | `#F0F5FF` |
| Fundo dos gráficos | `#101B33` |
| Traço de sinal sobre fundo escuro | `#5FA8FF` |

Botões, abas, indicadores de operação, campos, seleção de pontos e gráficos compartilham esses recursos. As cores das faixas de intensidade na planta continuam distinguindo os resultados; azul de seleção e marca não substitui as cores das medições. Avisos e falhas preservam suas cores semânticas.

O azul de ação tem contraste de aproximadamente 5,0:1 com branco e 4,6:1 com o fundo de realce. O traço do gráfico tem contraste de aproximadamente 7,0:1 com o fundo do gráfico. Esses cálculos verificam os pares de cores utilizados; não equivalem a uma auditoria completa de acessibilidade.

## Verificação

Ambiente: Windows x64, SDK .NET 10.0.405 e runtime .NET 10.0.16. A solução foi compilada em Release sem avisos ou erros e os **372 testes simulados passaram**. Não foram acrescentados testes de lógica para a troca visual.

Os componentes WPF foram renderizados com dados fictícios em 1800 × 1000, 1280 × 800 e 1000 × 700. A inspeção cobriu as abas de redes e de sinal, falta de dados, erro de consulta e a planta com pontos, filtros, zoom e resultados simulados, sem erros de binding. A aparência da marca foi conferida nos cabeçalhos e a paleta foi conferida nos controles e gráficos.

O ICO foi decodificado pelo WPF com os nove tamanhos esperados. A inspeção dos recursos PE do executável confirmou o grupo `RT_GROUP_ICON` com esses mesmos tamanhos. Essa verificação confirma a incorporação ao arquivo; não representa uma inspeção visual de todos os modos de exibição e caches de ícones do Explorer.

A revisão altera os recursos visuais e a configuração de ícone. Não houve nova coleta física nem alteração nas consultas Wi-Fi, no destino ICMP, nas permissões ou nos formatos de coleta e planta. As capturas e os arquivos de testes fictícios permanecem fora do controle de versão.
