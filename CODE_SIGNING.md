# Code signing policy — DJ ROBY MIX (PC)

Free code signing provided by SignPath.io, certificate by SignPath Foundation

> Status: **pendente de aprovação**. Esta política entra em vigor quando o
> projeto for aceito no programa gratuito de assinatura para open source da
> SignPath Foundation. Até lá, os executáveis são publicados sem assinatura.

## Quem faz o quê

- **Autor e mantenedor:** Luiz (Lubertomzk) — escreve e mantém o código
  neste repositório público.
- **Revisor:** Luiz (Lubertomzk). Contribuições de terceiros só entram no
  código depois de revisão e aprovação do mantenedor.
- **Aprovador de releases assinadas:** Luiz (Lubertomzk). Nenhuma release é
  assinada sem a aprovação manual dele no SignPath, uma por uma.

Todas as contas envolvidas (GitHub e SignPath) usam autenticação de dois
fatores (MFA).

## Como uma release assinada é produzida

1. O código fica neste repositório público, sob licença MIT.
2. A compilação oficial roda **somente no GitHub Actions**
   (`.github/workflows/build.yml`), em máquina hospedada pelo GitHub, a partir
   de uma tag de release (`v*`). Nenhum binário compilado fora desse fluxo é
   assinado.
3. O executável gerado é enviado ao SignPath pelo próprio workflow
   (`signpath/github-action-submit-signing-request`), que verifica a origem
   do build.
4. O mantenedor aprova manualmente a solicitação de assinatura no SignPath.
5. O executável assinado é publicado na release do GitHub. O editor exibido
   pelo Windows/SmartScreen é **SignPath Foundation**, titular do certificado.

## Regras

- Só são assinados binários gerados do código-fonte deste repositório.
- Não assinamos binários de terceiros, nem código fechado, nem versões
  modificadas fora deste repositório.
- O token de API do SignPath fica somente nos secrets do GitHub Actions
  (`SIGNPATH_API_TOKEN`) e nunca é publicado no código.
- A assinatura atesta a origem e a integridade do arquivo; ela não é uma
  garantia de que o programa seja livre de defeitos. O programa é fornecido
  "como está", nos termos da licença MIT.

## Verificação

Num executável assinado, clique com o botão direito → **Propriedades** →
aba **Assinaturas Digitais**: deve constar uma assinatura válida de
**SignPath Foundation**.
