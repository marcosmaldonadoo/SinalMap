# Como executar o SinalMap 1.3.0 no Windows

## Janela gráfica

1. Baixe [SinalMap-v1.3.0-win-x64.exe](https://github.com/marcosmaldonadoo/SinalMap/releases/download/v1.3.0/SinalMap-v1.3.0-win-x64.exe) na release oficial do repositório.
2. Salve o arquivo em uma pasta local. Esse é o aplicativo portátil completo; não há ZIP ou DLLs que precisem ficar ao lado dele.
3. Abra `SinalMap-v1.3.0-win-x64.exe`. O .NET necessário está incluído; não é preciso instalar SDK ou runtime separadamente.
4. Abra **Redes e canais** para ver os anúncios próximos em cache ou **Sinal** para acompanhar o RSSI em dBm. A janela seleciona automaticamente o adaptador quando há um único Wi-Fi conectado. Com vários, use **Site survey · Planta → Conexão** para escolher.
5. Use **Abrir coleta** (Ctrl+O) para consultar um JSON existente. **Ao vivo** (Ctrl+L) retoma o monitoramento.

O aplicativo requer Windows x64, adaptador Wi-Fi, driver e serviço WLAN AutoConfig em execução. Respeita o consentimento de localização quando exigido pelo Windows. Não requer executar como administrador para substituir esse consentimento. O download não é assinado digitalmente.

Na primeira abertura, as bibliotecas nativas incluídas são extraídas automaticamente para o cache do .NET em `%TEMP%/.net`; a pasta precisa permitir escrita. Isso faz parte da [publicação em arquivo único do .NET](https://learn.microsoft.com/en-us/dotnet/core/deploying/single-file/overview#native-libraries). O aplicativo continua sendo distribuído por um único arquivo; seus projetos e resultados são arquivos de trabalho separados.

O monitor solicita varreduras a cada 5 s. Para inspecionar o gráfico de sinal, passe o mouse sobre as leituras ou use as setas, Home e End com o gráfico em foco. Esc encerra a seleção.

Se a janela ficar branca por uma falha de aceleração gráfica, abra um PowerShell na pasta do executável e execute:

```powershell
./SinalMap-v1.3.0-win-x64.exe --software-rendering
```

Essa alternativa usa renderização por software somente no processo, sem modificar o Windows.

## Medir na planta da loja

1. Abra **Site survey · Planta** e use **Importar foto…** para escolher um PNG ou JPEG. Marque o roteador e crie os pontos do roteiro.
2. Vá até o local selecionado e use **Medir sinal** (Ctrl+M). A planta mostra o RSSI ao vivo no ponto ativo e a média de dez leituras ao concluir.
3. Use **Próximo** para percorrer os pontos. Em **Resumo**, defina uma referência para comparar a rodada seguinte.
4. Use **Salvar projeto** para guardar a imagem, as marcações e os vínculos históricos. As novas medições ficam na sessão.

Consulte o [guia do levantamento em campo](levantamento.md) para configurar metas, consultar canais observados no ponto e acompanhar trocas de AP.

## Console

Extraia `SinalMap-Console-v1.3.0-win-x64.zip` e abra um PowerShell nessa pasta:

```powershell
./SinalMap.Console.Probe.exe --list
./SinalMap.Console.Probe.exe --help
```

Para coletar, informe `--target` com um IPv4 autorizado. A coleta padrão do console não inicia as varreduras periódicas da janela. Para analisar um arquivo existente:

```powershell
./SinalMap.Console.Probe.exe --analyze ./ponto-01.json
```

## Verificar o download

O arquivo `SHA256SUMS.txt` da release contém os hashes do executável e do ZIP do console. Compare o valor com:

```powershell
Get-FileHash ./SinalMap-v1.3.0-win-x64.exe -Algorithm SHA256
```

O gráfico de canais usa RSSI em cache e largura anunciada nos elementos HT/VHT suportados; não mede tráfego, ruído ou utilização do canal. Dados incompletos impedem a sugestão. Consulte os [critérios e limites das redes próximas](redes-canais.md). As cores da planta representam RSSI observado nos pontos medidos. Dados ausentes permanecem indisponíveis. Projetos de planta e JSONs podem conter informações privadas; revise antes de compartilhar.
