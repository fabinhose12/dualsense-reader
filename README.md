# DualSense Reader 🎮

Um utilitário em **C# / .NET** para leitura e análise em tempo real dos dados enviados pelo controle **PlayStation 5 DualSense** via protocolo **HID (Human Interface Device)** por conexão USB ou Bluetooth.

---

## 🎯 Objetivos do Projeto

- [x] Conexão e detecção do dispositivo HID (Sony DualSense).
- [x] Leitura contínua dos relatórios de entrada (*Input Reports*).
- [x] Mapeamento completo dos analógicos (LX, LY, RX, RY).
- [x] Mapeamento dos botões (D-Pad, Ações, Ombro, Triggers e Touchpad).
- [ ] Leitura do giroscópio e acelerômetro.
- [ ] Envio de relatórios de funcionalidade (*Feature Reports*) para recalibração dos sensores e analógicos.
- [x] Interface gráfica no navegador, com zona morta e calibração de centro.

---

## 🛠️ Tecnologias Utilizadas

- **Linguagem:** C# (.NET 10)
- **Biblioteca HID:** [HidSharp](https://www.nuget.org/packages/HidSharp)
- **Servidor WebSocket:** [Fleck](https://www.nuget.org/packages/Fleck)
- **Plataforma Target:** Windows (suporte a Linux/macOS via .NET Cross-Platform)

---

## 🎮 Dispositivos Suportados

| Dispositivo | Vendor ID (VID) | Product ID (PID) |
| :--- | :---: | :---: |
| DualSense Standard (PS5) | `0x054C` | `0x0CE6` |
| DualSense Edge (PS5) | `0x054C` | `0x0DF2` |

---

## 🚀 Como Executar o Projeto

### Pré-requisitos
- [.NET 10 SDK](https://dotnet.microsoft.com/download) instalado.
- Um controle DualSense conectado via cabo USB ou Bluetooth.

> **Nota:** Certifique-se de fechar softwares como **Steam** ou **DS4Windows** antes de executar, pois eles podem tomar posse exclusiva da comunicação HID com o controle.

### Passo a Passo

1. **Clonar o repositório:**
   ```bash
   git clone https://github.com/fabinhose12/dualsense-reader.git
   cd dualsense-reader
   ```

2. **Restaurar dependências:**
   ```bash
   dotnet restore
   ```

3. **Executar o leitor:**
   ```bash
   dotnet run
   ```

4. **Abrir a tela:** abra o `index.html` no navegador do mesmo computador. A ordem não importa: a tela e o leitor se reconectam sozinhos.

### Sem um controle por perto

- `index.html?demo` mostra a tela com dados simulados.
- `dotnet run -- --testar` verifica a leitura dos relatórios USB e Bluetooth.

---

## 📂 Estrutura do Projeto

```text
DualSenseReader/
├── Program.cs            # Conexão com o controle e servidor WebSocket
├── DualSenseReport.cs    # Leitura dos relatórios HID e calibração
├── SelfTest.cs           # Verificação sem controle físico
├── index.html, style.css, app.js  # Tela no navegador
├── DualSenseReader.csproj # Arquivo de configuração e dependências do .NET
└── .gitignore           # Filtro de arquivos compilados e temporários
```

---

## 📝 Licença

Este projeto é de uso livre para fins de aprendizado e desenvolvimento pessoal.
