# Orientações para trabalhar no SinalMap

## Idioma

Escreva toda documentação em português brasileiro, incluindo README, guias, instruções, registros de decisões, descrições de mudanças e comentários de documentação no código. A versão em inglês está prevista para uma etapa futura e depende de uma solicitação do responsável pelo projeto. Preserve a grafia dos nomes de APIs, identificadores, caminhos e comandos.

## Escopo atual

Em 2026-10-20, após revisar a proposta e executar nova coleta física, o responsável autorizou o avanço para a janela WPF técnica de `docs/proposta-fase-1-wpf.md`, aceitando os limites do parecer da Fase 0. O escopo inclui o console existente e essa janela: seleção de interface/destino, coleta, cancelamento com salvamento parcial e análise local de JSON.

Em 2026-10-22, após revisar a implementação local solicitada, o responsável autorizou lançar a atualização com foto da planta, roteador e pontos marcados manualmente, vínculo das coletas e cores/valores das medições reais nos pontos. Também solicitou a distribuição da janela em um único executável portátil e autocontido para Windows x64. O projeto de planta tem formato próprio; o JSON de coleta mantém seu formato. Simulação de propagação, interpolação entre pontos e mapas de calor continuam fora do escopo. Casos físicos ainda não exercitados permanecem pendentes; o aceite não os transforma em testes aprovados.

Em 2026-12-12, após pedir o commit da versão anterior na main, o responsável solicitou substituir a coleta de 60 segundos da janela pelo teste de velocidade de internet. A integração é desenvolvida separadamente: download, upload e latência HTTP, início explícito, cancelamento com resultado parcial e escolha da pasta após o teste. Preservar leitura de históricos ICMP e projetos anteriores. O teste usa HTTPS pela interface Wi-Fi selecionada e pausa as varreduras durante as transferências. Os novos resultados têm formato próprio; não reutilizar o JSON de ProbeSession para taxas de velocidade. As cores na planta continuam sendo RSSI real, sem transformar Mbps em sinal. O console legado permanece disponível para compatibilidade. O novo fluxo requer validação física antes de publicação; o commit anterior com 60 segundos permanece como ponto de retorno.

Na solicitação seguinte de 2026-12-12, o responsável removeu o salvamento dos novos testes de velocidade. Não abrir seletor de pasta, gerar arquivo, criar pendência de salvamento ou gravar o resultado no projeto da planta. Resultados e cores dos novos testes permanecem somente na sessão atual; salvar o projeto preserva apenas imagem, marcações e vínculos históricos anteriores. Iniciar o teste também não deve solicitar nem executar salvamento do projeto. Preservar a leitura dos arquivos antigos.

Na solicitação posterior, o responsável removeu o teste de velocidade do aplicativo. A janela usa o monitor e o levantamento de RSSI na planta. Preserve a leitura dos arquivos históricos, incluindo o formato experimental de internet, e o console ICMP.

## Integridade das observações

Em 2026-12-03, o responsável aprovou publicar a revisão local como v1.2.1, incluindo navegação e organização da planta, simplificação da tela principal e gráfico das redes próximas em 2,4/5 GHz. A sugestão de canal é informativa, baseada nos anúncios BSS em cache, sem alterar o roteador, as permissões ou a cadência de varreduras. Larguras HT/VHT suportadas são identificadas como anunciadas; informações incompletas impedem a sugestão. Essa autorização não inclui simulação, mapas de calor, 6 GHz ou novos formatos de arquivo.

A extensão de 2026-10-20 solicitada pelo responsável inclui o valor de RSSI em dBm e seu gráfico ao vivo na janela. A publicação de amostras não deve bloquear a agenda; ausência e mudança de contexto precisam interromper a linha. Continuam vigentes a sessão de 60 segundos e as consultas/fontes já existentes.

A solicitação posterior inclui monitoramento contínuo de RSSI sem iniciar um teste, sem ICMP nem gravação, e sugestão do gateway IPv4 da interface selecionada. O monitor pausa antes de coleta ou abertura de histórico; a sugestão permanece editável e não substitui um destino alterado pelo usuário.

Em 2026-12-12, o responsável substituiu a edição de destino na janela pelo uso exclusivo do gateway IPv4 da interface Wi-Fi informado pelo Windows, reconsultado antes do teste. Sem um único gateway válido, impedir a coleta e manter o monitor disponível. A origem DHCP não é comprovada pela leitura da configuração do Windows. A pasta do resultado passa a ser escolhida após concluir ou cancelar a coleta; cancelar o seletor ou falhar ao gravar preserva a sessão em memória e o vínculo pendente da planta para nova tentativa. O console mantém seu destino explícito.

Após diagnóstico físico de RSSI estático em 2026-10-20, o responsável autorizou varredura Wi-Fi a cada 5 s também nos testes de 60 s, com registro de que o RTT pode ser afetado. A janela prioriza o RSSI da consulta em tempo real para um único enlace não MLO, mantendo a consulta tradicional como compatibilidade. Preservar os eventos de varredura e o aviso na sessão; sucesso do pedido não equivale a conclusão confirmada. O console não inicia varreduras na coleta padrão.

Não inventar medições, canais ou frequências. Valores não retornados ou não suportados devem permanecer nulos com o motivo registrado. Não converter qualidade percentual em RSSI medido. Identificar dados de cache e preservar os códigos de erro das APIs nativas. Testes simulados não comprovam recepção Wi-Fi em hardware real.

## Verificação

Compilar a solução em Release e executar os testes apropriados antes de entregar mudanças de código. Registrar o ambiente e distinguir testes simulados de coleta real. Não incluir resultados de clientes ou identificadores reais de rede em commits.

## Integração de alterações

O responsável autoriza o merge dos PRs quando o agente considerar a integração necessária, após revisar as mudanças e concluir as verificações pertinentes. Essa autorização dispensa nova confirmação para cada merge. Continuam valendo o escopo da fase atual e a proteção dos dados sensíveis.

Conduzir implementações, revisões e verificações rotineiras de forma autônoma. Solicitar a revisão do responsável antes de integrar grandes mudanças que possam causar problemas, como alterações incompatíveis no formato de dados, mudanças nas permissões ou no comportamento de rede e avanço de fase. Testes físicos que dependem do adaptador do usuário continuam exigindo sua participação; resultados simulados não os substituem.
