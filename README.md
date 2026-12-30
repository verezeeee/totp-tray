# TotpTray (protótipo)

Ícone na bandeja do Windows que mostra códigos TOTP. Hover mostra as favoritas, clique abre todas as contas.

| Tema claro | Tema escuro |
|---|---|
| ![Painel no tema claro](docs/painel-claro.png) | ![Painel no tema escuro](docs/painel-escuro.png) |

Os códigos das imagens são de contas de teste.

- `build.cmd`: compila com o C# do próprio Windows e roda os testes.
- `bin\TotpTray.exe --demo`: contas de teste, nada gravado em disco.
- `bin\TotpTray.exe`: contas reais em `%LOCALAPPDATA%\TotpTray\accounts.dat`, criptografadas com DPAPI.

No painel: clique copia o código (a área de transferência é limpa em 30s), estrela marca favorita,
botão direito remove. Pelo teclado: setas escolhem a conta, `Enter` copia, `Esc` fecha.

As cores seguem o tema claro ou escuro do Windows. O anel mostra os segundos restantes e fica vermelho nos 5 finais.

## Limites

- DPAPI não protege contra malware rodando no mesmo usuário do Windows.
- O arquivo só abre neste usuário e nesta máquina. Não serve como backup: mantenha 2fast, celular e recovery codes.
- Não usar com contas AWS prod, admin ou e-mail. Para contas da empresa, obter aval da TI antes.
- Os códigos dependem do relógio do Windows estar certo.
