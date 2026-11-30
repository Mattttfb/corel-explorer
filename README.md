# CorelExplorer — Explorador de Arquivos para CorelDRAW 2020

Docker nativo (WPF / .NET Framework 4.8) para **CorelDRAW Graphics Suite 2020 (64-bit)** inspirado no **Media Browser do Adobe Premiere Pro**, otimizado para pastas grandes em rede e fluxos gráficos.

## Instalação rápida (para colegas de trabalho)

Não é necessário compilar nada:

1. Baixe o pacote **`CorelExplorer-v1.0.0.zip`** na aba **[Releases](https://github.com/Mattttfb/corel-explorer/releases/latest)**.
2. Extraia o arquivo `.zip` para uma pasta qualquer.
3. **Feche o CorelDRAW 2020** e dê duplo clique em **`INSTALAR.bat`** (aceite a solicitação de Administrador do Windows).
4. Abra o CorelDRAW 2020 e acesse:
   **Janela → Janelas de encaixe → Explorador de Arquivos**
   *(ou **Window → Dockers → Explorador de Arquivos**)*.

Para remover depois, execute **`DESINSTALAR.bat`**.

## Recursos

- **Desempenho 60 FPS (Virtualização real + Win32 `FindFirstFileExW`)**: abre instantaneamente pastas de rede com mais de 10.000 itens carregando apenas as miniaturas visíveis na tela.
- **Abas persistentes**: abra várias pastas simultaneamente, fixe abas importantes, duplique ou feche com clique do meio (`Ctrl+T` / `Ctrl+W`).
- **Pastas Favoritas + Servidor**: salve pastas com a estrela `★`, adicione caminhos locais ou de rede (`\\servidor\pasta`) pelo botão `+` ou arraste pastas para a barra lateral. Inclui atalhos iniciais para `\\192.168.18.66\d` (*Setor de Artes* e *Setor de Impressão*).
- **Acesso Rápido real do Windows**: sincroniza automaticamente as pastas fixadas e recentes do Windows Explorer na barra lateral.
- **Pesquisa estilo Windows Explorer + Filtros avançados**:
  - Ao pesquisar uma pasta e entrar nela, a pesquisa é limpa automaticamente para mostrar todo o conteúdo interno da pasta.
  - Filtros por **Data** (`Hoje`, `Ontem`, `Últimos 7 dias`, `Últimos 30 dias`, `Este mês`, `Este ano` e `Período...`), **Tamanho** (`< 1 MB`, `1 – 20 MB`, `> 20 MB`) e **Tipo** (`Todos`, `Gráficos`, `CDR`, `Imagens`, `Vetores`, `PDF/AI`, `Pastas`, `Arquivos`).
- **Histórico Inteligente**: registra arquivos abertos/importados/arrastados pelo Explorador e monitora documentos abertos, salvos e exportados no próprio CorelDRAW 2020.
- **Pré-visualização & Quick Look**: miniaturas rápidas para `.CDR` / `.CDT` (leitura direta da miniatura ZIP sem bloquear o arquivo), imagens raster e formatos gráficos via Windows Shell, além de ampliação com `Espaço`.
- **Duplo clique inteligente**: abre `.CDR`/`.CDT` como documento, navega dentro de atalhos `.lnk` de pasta e importa imagens/vetores/PDF diretamente no documento ativo.

## Como compilar a partir do código-fonte

```powershell
powershell -ExecutionPolicy Bypass -File ".\build.ps1"
```

- **Preview Standalone (fora do CorelDRAW)**: `.\dist\StandalonePreview.exe`
- **Instalar build local**: `powershell -ExecutionPolicy Bypass -File ".\install.ps1"`

## Atalhos de Teclado

| Atalho | Ação |
| --- | --- |
| `Espaço` | Abre/fecha pré-visualização ampliada (Quick Look) |
| `Enter` | Abre pasta ou executa ação inteligente no arquivo |
| `Backspace` | Sobe para a pasta pai |
| `F5` | Atualiza a pasta atual |
| `Ctrl+T` | Nova aba |
| `Ctrl+W` | Fecha a aba atual (se não estiver fixada) |
| `Ctrl+F` | Foca na caixa de pesquisa |
| `Ctrl+L` | Edita o caminho da pasta manualmente |
| `Esc` | Fecha Quick Look / limpa pesquisa |
