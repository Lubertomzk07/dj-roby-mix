using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace DJRobyMix
{
    static class Programa
    {
        [STAThread]
        static void Main()
        {
            // Rede de seguranca: erro inesperado vira mensagem em PT-BR,
            // nunca fecha o programa calado (ex.: excecao na varredura de
            // musicas ou no desenho). ThreadException cobre a thread da
            // janela; UnhandledException cobre as threads de fundo.
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += delegate(object sender, System.Threading.ThreadExceptionEventArgs e)
            {
                MostrarErro(e.Exception);
            };
            AppDomain.CurrentDomain.UnhandledException += delegate(object sender, UnhandledExceptionEventArgs e)
            {
                MostrarErro(e.ExceptionObject as Exception);
            };
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new Janela());
        }

        static bool mostrandoErro = false;
        static void MostrarErro(Exception ex)
        {
            if (mostrandoErro) return; // evita pilha de janelas de erro
            mostrandoErro = true;
            try
            {
                MessageBox.Show(
                    "Ops! Aconteceu um erro inesperado, mas o programa continua aberto.\n\nDetalhe: "
                    + (ex != null ? ex.Message : "erro desconhecido"),
                    "DJ ROBY MIX", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            catch { }
            mostrandoErro = false;
        }
    }

    class Janela : Form
    {
        const string URL_STREAM = "https://stream.zeno.fm/gwd4cb07g18uv";
        // Reserva sem HTTPS: o Windows Media Player de um Windows 7
        // antigo pode nao negociar TLS 1.2 com o servidor da Zeno.
        // Se a primeira tentativa HTTPS falhar, a reconexao automatica
        // usa este endereco http (mesma radio, mesma qualidade; testado:
        // redireciona para o stream MP3). No Windows 10/11 o HTTPS
        // continua sendo o caminho normal.
        const string URL_STREAM_HTTP = "http://stream.zeno.fm/gwd4cb07g18uv";
        const string URL_META = "https://api.zeno.fm/mounts/metadata/subscribe/gwd4cb07g18uv";
        // Link do botao "Mais musicas" (SoundCloud do Luiz, tirado da pagina da radio no Zeno).
        // Para trocar depois, e so mudar esta linha e recompilar.
        const string URL_MAIS_MUSICAS = "https://soundcloud.com/luiz-roberto-bittencourt";
        // Redes sociais da lateral (so icones: Facebook, Instagram e
        // SoundCloud). O Luiz vai mandar as redes dele depois: para
        // trocar, e so mudar estas tres linhas e recompilar.
        const string URL_FACEBOOK = "https://www.facebook.com/Lubertomzk/";
        const string URL_INSTAGRAM = "https://www.instagram.com/luberto007/";
        const string URL_SOUNDCLOUD = "https://soundcloud.com/luiz-roberto-bittencourt";
        // Todas as extensoes de audio conhecidas que o Windows/motor pode
        // tocar. Alem desta lista fixa, a varredura tambem aceita qualquer
        // extensao que o registro do Windows da pessoa marque como audio
        // (PerceivedType=audio ou Content Type audio/* em HKCR), para
        // incluir formatos que o PC dela reconhece. Listar nao promete
        // tocar: sem codec, o erro aparece em PT-BR com o nome do arquivo.
        static readonly string[] ExtensoesBase = {
            ".mp3", ".mp2", ".mp1", ".mpa", ".m2a", ".wav", ".wave", ".wma",
            ".aac", ".m4a", ".m4b", ".m4p", ".m4r", ".alac", ".mp4", ".m4v",
            ".mov", ".flac", ".ogg", ".oga", ".ogx", ".opus", ".spx", ".aif",
            ".aiff", ".aifc", ".caf", ".amr", ".awb", ".dvf", ".msv", ".3gp",
            ".3gpp", ".3g2", ".3ga", ".aa", ".aax", ".act", ".ape", ".au",
            ".snd", ".dss", ".gsm", ".ikm", ".ivs", ".mmf", ".mpc", ".mpp",
            ".mp+", ".msc", ".nmf", ".ra", ".ram", ".raw", ".rf64", ".shn",
            ".tta", ".voc", ".vox", ".wv", ".8svx", ".cda", ".mid", ".midi",
            ".kar", ".rmi", ".weba", ".webm", ".mkv", ".mka", ".ts", ".m2ts",
            ".mts", ".ac3", ".eac3", ".dts", ".dtshd", ".a52", ".oma", ".at3",
            ".at9", ".sbc", ".adts", ".latm", ".loas", ".fla", ".ogv", ".bwf",
            ".w64", ".asf", ".wmv", ".avi", ".mpg", ".mpeg", ".mpga"
        };
        static List<string> extensoesAudio; // base + registro (cache)

        static bool EhExtensaoAudio(string ext)
        {
            if (string.IsNullOrEmpty(ext)) return false;
            ext = ext.ToLowerInvariant();
            if (extensoesAudio == null)
            {
                List<string> listaExt = new List<string>(ExtensoesBase);
                try
                {
                    // Formatos que o PC da pessoa reconhece como audio,
                    // mesmo fora da lista fixa. Roda uma vez, na thread de
                    // varredura; qualquer falha aqui so usa a lista fixa.
                    using (RegistryKey raiz = Registry.ClassesRoot)
                    {
                        foreach (string nome in raiz.GetSubKeyNames())
                        {
                            try
                            {
                                if (nome.Length < 2 || nome.Length > 11 || nome[0] != '.') continue;
                                string e = nome.ToLowerInvariant();
                                if (listaExt.Contains(e)) continue;
                                bool valida = true;
                                for (int i = 1; i < e.Length; i++)
                                {
                                    char c = e[i];
                                    if (!((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '+'))
                                    { valida = false; break; }
                                }
                                if (!valida) continue;
                                using (RegistryKey k = raiz.OpenSubKey(nome))
                                {
                                    if (k == null) continue;
                                    string percebido = k.GetValue("PerceivedType") as string;
                                    string conteudo = k.GetValue("Content Type") as string;
                                    if ((percebido != null && percebido.Equals("audio", StringComparison.OrdinalIgnoreCase))
                                        || (conteudo != null && conteudo.StartsWith("audio/", StringComparison.OrdinalIgnoreCase)))
                                        listaExt.Add(e);
                                }
                            }
                            catch { /* uma extensao problematica nao para o resto */ }
                        }
                    }
                }
                catch { /* sem registro: fica a lista fixa ampla */ }
                extensoesAudio = listaExt;
            }
            return extensoesAudio.Contains(ext);
        }

        Image logo, capaRadio, banner;
        Image logoApp; // logo "APP BY LUBERTOMZK" do rodape da lateral
        Image fotoUsuario; // fotinha escolhida pela pessoa (null = foto padrao da radio)
        string fotoUsuarioBase64 = ""; // foto reduzida (JPEG 256x256) guardada no registro
        string nomeUsuario = ""; // nome/nick da pessoa, ao lado da fotinha (registro)
        Image capaLocal; // capa embutida da faixa local (null = usa capa da radio)
        int versaoCapaLocal = 0; // muda a cada faixa: invalida o cache da cena
        dynamic tocador; // Windows Media Player (ja vem no Windows)
        bool modoLocal = false;
        bool tocando = false;
        bool querTocarRadio = false;
        // Estado visual da radio: 0 neutro (parado/pausado), 1 conectando,
        // 2 AO VIVO verde (tocando de verdade), 3 reconectando apos queda.
        // Verde so no 2: nunca fingir "conectado" sem som tocando.
        int estadoRadio = 0;
        double statusFase = 0; // relogio da animacao do status (pontinhos/pulso)
        string status = "Parado";
        string tituloRadio = "DJ ROBY MIX";
        string artistaRadio = "Radio DJ Roby Streaming online 24HR's";
        DateTime inicioEscuta;
        TimeSpan tempoEscuta = TimeSpan.Zero;
        int volume = 80;
        double brilhoFase = -1; // -1 parado; 0..1 varredura suave do brilho na logo
        GraphicsPath recorteLogo; // silhueta da logo (brilho so dentro dela)
        GraphicsPath recorteLogoApp; // silhueta da logo App By (idem)
        int contadorBrilho = 0;
        double eqFase = 0;
        List<string> musicas = new List<string>();
        bool dialogoPastaAberto = false; // evita abrir dois seletores de pasta
        volatile int geracaoVarredura = 0; // invalida varredura antiga ao trocar de pasta
        bool procurandoMusicas = false;
        string resumoPasta = ""; // "123 musicas encontradas" / mensagem de pasta vazia
        DateTime inicioFaixaLocal = DateTime.MinValue; // quando a faixa local comecou
        bool querTocarLocal = false; // play local pedido, aguardando o player
        bool retomouPlayLocal = false; // ja tentou play de novo no estado "pronto"
        int indiceLocal = -1;
        string pastaMusicas = "";
        string tituloLocal = "Nenhuma música selecionada";
        string artistaLocal = "Escolha uma pasta com suas músicas";
        double duracaoLocal = 0, posicaoLocal = 0;
        bool arrastandoProgresso = false, arrastandoVolume = false;
        DateTime ultimaTentativa = DateTime.MinValue;
        int falhasSeguidas = 0;

        // Lista de musicas desenhada pelo proprio programa (sem ListBox):
        // o ListBox owner-drawn sobre a janela que se repinta a cada
        // 120ms mostrava so 1 item de 1265 no PC do Luiz. Desenhando aqui,
        // rolagem/clique/destaque ficam sob nosso controle e so os itens
        // visiveis sao desenhados (leve com milhares de musicas).
        int indiceSelecionado = -1; // item marcado na lista
        int rolagemLista = 0; // primeiro item visivel
        Rectangle rLista = Rectangle.Empty;
        Rectangle rRolagem = Rectangle.Empty; // barra de rolagem da lista
        Rectangle rPolegarRolagem = Rectangle.Empty; // polegar da barra
        bool arrastandoRolagem = false;
        int deslocamentoRolagem = 0;
        const int AlturaItemLista = 30;
        DateTime ultimaRetentativaPlay = DateTime.MinValue;
        string arquivoLocalAtual = ""; // caminho da faixa local pedida
        // Avanco automatico ("apertei uma, toca todas"): o WMPlayer nem
        // sempre avisa o fim do mesmo jeito — as vezes vem MediaEnded
        // (8), as vezes Stopped (1) ou Ready (10) com a posicao ja
        // zerada. Por isso guardamos se a faixa tocou de verdade, a
        // maior posicao alcancada e quando ela tocou pela ultima vez.
        bool faixaLocalTocou = false;
        double maiorPosicaoLocal = 0;
        DateTime ultimaVezTocandoLocal = DateTime.MinValue;
        int falhasLocaisSeguidas = 0; // trava anti-loop ao pular faixas ruins
        // Retentativas da MESMA faixa antes de pular: 0 = abertura normal
        // (newMedia), 1 = URL com o caminho puro, 2 = URL file:// escapada.
        // So depois de esgotar as tres e que a faixa e pulada.
        int tentativasAberturaLocal = 0;
        // Sequencia de tentativas da faixa atual. Codigos: 0/1/2 = os
        // tres caminhos do Windows Media Player; 3 = DirectShow (filtros/
        // codecs instalados no Windows); 4 = MCI do winmm (codecs
        // DirectShow/ACM legados). Normal: WMP primeiro. Se a extensao
        // nao bate com o formato REAL do arquivo (ex.: FLAC renomeado
        // para .mp3), os motores que farejam o conteudo vao primeiro.
        // Sem WMPlayer no PC, so os motores reserva.
        int[] sequenciaTentativasLocal = new int[] { 0, 1, 2, 3, 4 };
        int posicaoSequenciaLocal = 0;
        string formatoRealLocal = ""; // MP3, FLAC, OGG... pelo cabecalho
        bool extensaoDivergenteLocal = false;
        int motorLocalAtual = 0; // 0 = WMPlayer, 1 = DirectShow, 2 = MCI
        // Motor reserva DirectShow (interfaces COM do proprio Windows)
        IGraphBuilderDS grafoDS;
        IMediaControlDS controleDS;
        IMediaSeekingDS buscaDS;
        IBasicAudioDS audioDS;
        IMediaEventExDS eventoDS;
        bool reservaTocando = false;
        bool reservaPausada = false;
        double reservaUltimaPosicao = -1;
        DateTime reservaUltimoAvancoPosicao = DateTime.MinValue;
        bool mciAberto = false;
        const string AliasMci = "robyDjMixReserva";
        DateTime inicioTentativaLocal = DateTime.MinValue; // inicio da tentativa atual
        // Erro/fim que chegou cedo demais (player ainda abrindo): fica
        // guardado e so vira falha apos o periodo de graca, se a faixa
        // nao comecar a tocar. Erro de midia anterior e descartado.
        string erroLocalPendente = null;
        DateTime erroLocalPendenteEm = DateTime.MinValue; // quando o erro pendente chegou
        bool puloAgendado = false; // faixa falhou: pular apos breve espera
        int indicePuloAgendado = -1;
        DateTime pularFaixaEm = DateTime.MinValue;
        System.Windows.Forms.Timer relogio;
        // Otimizacao de CPU: a cena estatica (fundo, banner, capa, cartao,
        // textos, lista, botoes) e pre-renderizada UMA vez num bitmap em
        // cache e so refeita quando algo dela muda (assinatura). No uso
        // normal, cada quadro so blita o cache e desenha por cima os
        // pedacinhos dinamicos: brilho da logo, equalizador, selo ON AIR,
        // barra de progresso/tempo e volume. Antes, um timer de 120ms
        // repintava a janela inteira com imagens grandes redimensionadas
        // em HighQualityBicubic a cada frame (~8x/s): 5% de CPU num i7.
        Bitmap cacheCena;
        string assinaturaCache = null;
        Rectangle cartaoCache, rCapaCache, rEq;
        // Regioezinhas do status animado da radio (cabecalho + linha de
        // status): sao as unicas repintadas pela animacao, por cima do
        // cache da cena. Nada de repintar a janela inteira por frame.
        Rectangle rCabecalhoRadio, rStatusRadio;
        // Fontes do status criadas uma vez so (animacao nao aloca fonte
        // a cada quadro).
        Font fonteCabecalhoRadio = new Font("Segoe UI", 10f, FontStyle.Bold);
        Font fonteStatusRadio = new Font("Segoe UI", 10.5f, FontStyle.Bold);
        int ixConteudo, iwConteudo;
        DateTime proximoBrilho = DateTime.Now.AddSeconds(2);
        DateTime inicioBrilho = DateTime.MinValue;
        DateTime ultimoTic = DateTime.Now;

        // areas clicaveis (recalculadas no desenho)
        Rectangle rPlay, rAnterior, rProxima, rParar, rReconectar, rProgresso, rVolume;
        Rectangle rGuiaRadio, rGuiaLocal, rPasta, rLogo, rLogoApp, rAleatorio, rRepetir, rMaisMusicas;
        Rectangle rFoto; // fotinha clicavel na lateral
        Rectangle rNome; // nome/nick ao lado da fotinha (clique troca so o nome)
        ToolTip dicaFoto;
        bool dicaFotoVisivel = false;
        bool aleatorio = false;
        int repetir = 0; // 0 desligado, 1 repetir tudo, 2 repetir 1
        Random sorteio = new Random();
        // Icones das redes na lateral: area clicavel + nome (dica) + link.
        class RedeSocial
        {
            public Rectangle Area;
            public string Nome;
            public string Url;
            public int Tipo; // 0 Facebook, 1 Instagram, 2 SoundCloud
            public RedeSocial(Rectangle area, string nome, string url, int tipo)
            {
                Area = area; Nome = nome; Url = url; Tipo = tipo;
            }
        }
        List<RedeSocial> redes = new List<RedeSocial>();
        string dicaRedeAtual = ""; // rede sob o mouse (para a dica nao piscar)

        // Item da pilha manual da varredura de pastas. Classe simples
        // propria, sem Stack<T>/Tuple: compilando com mcs (Mono), o
        // Stack<T> e referenciado como se estivesse no mscorlib, mas no
        // .NET Framework do Windows ele fica no System.dll — o programa
        // quebrava ao procurar musicas ("Nao foi possivel carregar o
        // tipo System.Collections.Generic.Stack`1 do assembly mscorlib").
        // List<T> como pilha (Add + remover do fim) carrega em qualquer
        // .NET Framework 4.x limpo.
        class ItemPasta
        {
            public string Caminho;
            public int Profundidade;
            public ItemPasta(string caminho, int profundidade)
            {
                Caminho = caminho;
                Profundidade = profundidade;
            }
        }

        public Janela()
        {
            Text = "DJ ROBY MIX";
            ClientSize = new Size(1020, 620);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Color.FromArgb(10, 8, 24);
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint
                | ControlStyles.OptimizedDoubleBuffer, true);
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            // Imagens pre-escaladas uma unica vez para o tamanho de
            // exibicao (originais descartadas): nada de redimensionar
            // imagem grande a cada pintura.
            logo = EscalarPara(CarregarImagem("logo.png"), 256, 208);
            capaRadio = CobrirPara(CarregarImagem("capa.jpg"), 330, 330);
            banner = CobrirPara(CarregarImagem("banner.jpg"), 1020, 150);
            logoApp = EscalarPara(CarregarImagem("logo-app.png"), 128, 128);

            KeyPreview = true; // setas/Enter na lista de musicas

            dicaFoto = new ToolTip();
            dicaFoto.InitialDelay = 350;
            dicaFoto.ReshowDelay = 200;

            LerRegistro();
            CriarTocador();

            relogio = new System.Windows.Forms.Timer();
            relogio.Interval = 250;
            relogio.Tick += delegate { Tic(); };
            relogio.Start();

            Thread t = new Thread(OuvirMetadados);
            t.IsBackground = true;
            t.Start();

            FormClosing += delegate
            {
                geracaoVarredura++; // cancela a varredura em andamento
                procurandoMusicas = false;
                try { if (tocador != null) tocador.controls.stop(); } catch { }
                PararMotorReserva();
                if (cacheCena != null) { cacheCena.Dispose(); cacheCena = null; }
                SalvarRegistro();
            };
        }

        Image CarregarImagem(string nome)
        {
            Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(nome);
            if (s == null) return null;
            return Image.FromStream(s);
        }

        // Reduz a imagem para caber em (largura x altura) uma unica vez,
        // descartando a original. Qualidade alta aqui e barata: roda 1x.
        static Image EscalarPara(Image img, int largura, int altura)
        {
            if (img == null) return null;
            if (img.Width <= largura && img.Height <= altura) return img;
            double escala = Math.Min((double)largura / img.Width, (double)altura / img.Height);
            int w = Math.Max(1, (int)Math.Round(img.Width * escala));
            int h = Math.Max(1, (int)Math.Round(img.Height * escala));
            Bitmap bmp = new Bitmap(w, h);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(img, 0, 0, w, h);
            }
            img.Dispose();
            return bmp;
        }

        // Recorta/escala para cobrir exatamente (largura x altura), 1x.
        static Image CobrirPara(Image img, int largura, int altura)
        {
            if (img == null) return null;
            Bitmap bmp = new Bitmap(largura, altura);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                double escala = Math.Max((double)largura / img.Width, (double)altura / img.Height);
                int w = (int)Math.Ceiling(img.Width * escala);
                int h = (int)Math.Ceiling(img.Height * escala);
                g.DrawImage(img, (largura - w) / 2, (altura - h) / 2, w, h);
            }
            img.Dispose();
            return bmp;
        }

        // Layout fixo da janela (1020x620): calculado sem desenhar, para
        // o clique e a repintura parcial saberem onde fica cada area.
        void CalcularLayout()
        {
            Rectangle tela = ClientRectangle;
            // Topo da lateral livre para o rosto do banner aparecer:
            // a logo Roby DJ Mix (menor, sem exagero) fica no vao entre
            // foto/nome e a logo App By, empilhada e centralizada.
            rLogo = new Rectangle(38, tela.Height - 196, 96, 77);
            rLogoApp = new Rectangle(36, tela.Height - 110, 100, 100);
            rGuiaRadio = new Rectangle(14, 140, 140, 54);
            rGuiaLocal = new Rectangle(14, 202, 140, 54);
            // So 3 icones de redes, lado a lado (sem lista de texto):
            // Facebook, Instagram e SoundCloud, desenhados por codigo.
            redes.Clear();
            redes.Add(new RedeSocial(new Rectangle(18, 282, 40, 40), "Facebook", URL_FACEBOOK, 0));
            redes.Add(new RedeSocial(new Rectangle(66, 282, 40, 40), "Instagram", URL_INSTAGRAM, 1));
            redes.Add(new RedeSocial(new Rectangle(114, 282, 40, 40), "SoundCloud", URL_SOUNDCLOUD, 2));
            // Perfil logo abaixo das redes, agrupado no topo da lateral.
            rFoto = new Rectangle(12, 338, 76, 76);
            rNome = new Rectangle(90, 338, 74, 76);
            cartaoCache = new Rectangle(172, 26, tela.Width - 198, tela.Height - 52);
            rCapaCache = new Rectangle(cartaoCache.X + 26, cartaoCache.Y + 26, 330, 330);
            ixConteudo = rCapaCache.Right + 30;
            iwConteudo = cartaoCache.Right - ixConteudo - 26;
            rEq = new Rectangle(ixConteudo, cartaoCache.Y + 24, 34, 24);
            // Cabecalho ("TOCANDO AGORA / CONECTANDO...") estreito, sem
            // alcancar o botao "Mais musicas"; status abaixo do artista.
            rCabecalhoRadio = new Rectangle(ixConteudo, cartaoCache.Y + 20, 238, 32);
            rStatusRadio = new Rectangle(ixConteudo, cartaoCache.Y + 214, iwConteudo, 34);
            if (modoLocal)
            {
                rPasta = new Rectangle(ixConteudo, cartaoCache.Y + 56, 230, 36);
                rLista = new Rectangle(ixConteudo, cartaoCache.Y + 104, iwConteudo, 240);
            }
            else
            {
                rPasta = Rectangle.Empty;
                rLista = Rectangle.Empty; rRolagem = Rectangle.Empty; rPolegarRolagem = Rectangle.Empty;
            }
            int py = cartaoCache.Bottom - 158;
            rProgresso = new Rectangle(cartaoCache.X + 40, py, cartaoCache.Width - 80, 44);
            int cy = cartaoCache.Bottom - 96;
            int centro = cartaoCache.X + cartaoCache.Width / 2;
            rPlay = new Rectangle(centro - 36, cy - 36, 72, 72);
            rAnterior = new Rectangle(centro - 118, cy - 26, 52, 52);
            rProxima = new Rectangle(centro + 66, cy - 26, 52, 52);
            rParar = new Rectangle(centro - 186, cy - 26, 52, 52);
            rReconectar = new Rectangle(centro + 134, cy - 26, 52, 52);
            rAleatorio = new Rectangle(centro - 258, cy - 26, 52, 52);
            rRepetir = new Rectangle(centro + 206, cy - 26, 52, 52);
            rMaisMusicas = new Rectangle(cartaoCache.Right - 196, cartaoCache.Y + 22, 170, 36);
            Rectangle rVolCaixa = new Rectangle(cartaoCache.X + 40, cartaoCache.Bottom - 44, cartaoCache.Width - 80, 34);
            // 52 do alto-falante + 112 reservados para "Volume 100%"
            rVolume = new Rectangle(rVolCaixa.X + 52, rVolCaixa.Y + 6, rVolCaixa.Width - 164, 22);
        }

        // Tudo que aparece na cena estatica. Se nada disto mudou, o cache
        // e reaproveitado e nenhum desenho pesado acontece. Volume,
        // progresso/tempo, equalizador, brilho e pulso ON AIR ficam de
        // fora de proposito: sao desenhados por cima, so na regiao deles.
        string AssinaturaCena()
        {
            return string.Concat(
                modoLocal ? "L" : "R", tocando ? "1" : "0", estadoRadio.ToString(), "|", status, "|",
                tituloRadio, "|", artistaRadio, "|", tituloLocal, "|", artistaLocal, "|",
                resumoPasta, "|", procurandoMusicas ? "1" : "0", "|", pastaMusicas, "|",
                musicas.Count.ToString(), "|", rolagemLista.ToString(), "|",
                indiceSelecionado.ToString(), "|", indiceLocal.ToString(), "|",
                aleatorio ? "1" : "0", repetir.ToString(), "|",
                fotoUsuario != null ? System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(fotoUsuario).ToString() : "-",
                "|", nomeUsuario, "|",
                versaoCapaLocal.ToString(),
                "|", ClientSize.Width.ToString(), "x", ClientSize.Height.ToString());
        }

        void GarantirCache()
        {
            string assinatura = AssinaturaCena();
            if (cacheCena != null && assinatura == assinaturaCache
                && cacheCena.Width == ClientSize.Width && cacheCena.Height == ClientSize.Height)
                return;
            if (cacheCena != null) cacheCena.Dispose();
            cacheCena = new Bitmap(Math.Max(1, ClientSize.Width), Math.Max(1, ClientSize.Height));
            using (Graphics g = Graphics.FromImage(cacheCena))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                DesenharCenaEstatica(g);
            }
            assinaturaCache = assinatura;
        }

        void LerRegistro()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\DJRobyMix"))
                {
                    if (k != null)
                    {
                        pastaMusicas = (string)k.GetValue("PastaMusicas", "");
                        volume = (int)k.GetValue("Volume", 80);
                        fotoUsuarioBase64 = (string)k.GetValue("FotoUsuario", "");
                        nomeUsuario = (k.GetValue("NomeUsuario", "") as string) ?? "";
                        nomeUsuario = nomeUsuario.Trim();
                        if (nomeUsuario.Length > 40) nomeUsuario = nomeUsuario.Substring(0, 40);
                        if (!string.IsNullOrEmpty(fotoUsuarioBase64))
                        {
                            try
                            {
                                byte[] bytes = Convert.FromBase64String(fotoUsuarioBase64);
                                using (MemoryStream ms = new MemoryStream(bytes))
                                    fotoUsuario = new Bitmap(Image.FromStream(ms));
                            }
                            catch { fotoUsuario = null; fotoUsuarioBase64 = ""; }
                        }
                    }
                }
            }
            catch { }
            if (volume < 0) volume = 0; if (volume > 100) volume = 100;
        }

        void SalvarRegistro()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(@"Software\DJRobyMix"))
                {
                    k.SetValue("PastaMusicas", pastaMusicas ?? "");
                    k.SetValue("Volume", volume);
                    if (string.IsNullOrEmpty(fotoUsuarioBase64))
                    {
                        try { k.DeleteValue("FotoUsuario", false); } catch { }
                    }
                    else k.SetValue("FotoUsuario", fotoUsuarioBase64);
                    if (string.IsNullOrEmpty(nomeUsuario))
                    {
                        try { k.DeleteValue("NomeUsuario", false); } catch { }
                    }
                    else k.SetValue("NomeUsuario", nomeUsuario);
                }
            }
            catch { }
        }

        void CriarTocador()
        {
            try
            {
                Type tipo = Type.GetTypeFromProgID("WMPlayer.OCX");
                tocador = Activator.CreateInstance(tipo);
                tocador.settings.autoStart = false;
                tocador.settings.volume = volume;
                tocador.settings.enableErrorDialogs = false;
            }
            catch
            {
                tocador = null;
                status = "Erro: o Reprodutor de Mídia do Windows não foi encontrado neste PC.";
            }
        }

        // ---------- radio ----------
        void TocarRadio()
        {
            if (tocador == null) return;
            PararMotorReserva(); // radio e musica local nunca juntas
            modoLocal = false;
            querTocarRadio = true; querTocarLocal = false; puloAgendado = false;
            ultimaTentativa = DateTime.Now;
            estadoRadio = 1; statusFase = 0; // conectando: pontinhos animados
            status = "Conectando à rádio...";
            try
            {
                // Primeira tentativa sempre HTTPS. Se ja falhou uma vez
                // seguida (ex.: Windows 7 sem TLS 1.2 no Media Player),
                // a reconexao usa o endereco http de reserva. Ao tocar,
                // falhasSeguidas zera e o proximo play volta ao HTTPS.
                tocador.URL = falhasSeguidas >= 1 ? URL_STREAM_HTTP : URL_STREAM;
                tocador.controls.play();
                inicioEscuta = DateTime.Now;
            }
            catch
            {
                estadoRadio = 0; querTocarRadio = false;
                status = "Erro ao conectar. Toque em Reconectar para tentar de novo.";
            }
            Invalidate();
        }

        void Pausar()
        {
            if (motorLocalAtual != 0) PausarMotorReserva();
            else try { tocador.controls.pause(); } catch { }
            tocando = false; querTocarLocal = false; puloAgendado = false;
            if (!modoLocal) { querTocarRadio = false; estadoRadio = 0; tempoEscuta += DateTime.Now - inicioEscuta; }
            status = "Pausado";
            Invalidate();
        }

        void Parar()
        {
            PararMotorReserva();
            try { tocador.controls.stop(); } catch { }
            tocando = false; querTocarRadio = false; querTocarLocal = false; puloAgendado = false;
            estadoRadio = 0;
            tempoEscuta = TimeSpan.Zero;
            status = "Parado";
            Invalidate();
        }

        void OuvirMetadados()
        {
            while (true)
            {
                try
                {
                    // TLS 1.2 forcado pelo VALOR numerico (3072), sem usar
                    // SecurityProtocolType.Tls12: esse nome so existe no
                    // .NET Framework 4.5+, e o programa tambem roda no 4.0
                    // (Windows 7). 768 = TLS 1.1, 192 = TLS 1.0, de reserva.
                    // Se o Windows nao suportar, os metadados simplesmente
                    // nao chegam (nome da musica nao aparece), mas a radio
                    // continua tocando normalmente.
                    try
                    {
                        ServicePointManager.SecurityProtocol =
                            (SecurityProtocolType)(3072 | 768 | 192);
                    }
                    catch
                    {
                        try { ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls; }
                        catch { }
                    }
                    HttpWebRequest req = (HttpWebRequest)WebRequest.Create(URL_META);
                    req.UserAgent = "DJRobyMix-PC/1.0";
                    req.Timeout = 15000;
                    using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                    using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                    {
                        string linha;
                        while ((linha = sr.ReadLine()) != null)
                        {
                            if (!linha.StartsWith("data:")) continue;
                            Match m = Regex.Match(linha, "\"streamTitle\"\\s*:\\s*\"((?:\\\\.|[^\"\\\\])*)\"");
                            if (!m.Success) continue;
                            string titulo = Regex.Unescape(m.Groups[1].Value).Trim();
                            if (titulo.Length == 0) continue;
                            string art = "DJ ROBY MIX", mus = titulo;
                            int sep = titulo.IndexOf(" - ");
                            if (sep > 0) { art = titulo.Substring(0, sep).Trim(); mus = titulo.Substring(sep + 3).Trim(); }
                            string musF = mus, artF = art;
                            PostarUI(delegate
                            {
                                if (tituloRadio == musF && artistaRadio == artF) return;
                                tituloRadio = musF; artistaRadio = artF;
                                if (!modoLocal) Invalidate();
                            });
                        }
                    }
                }
                catch { }
                Thread.Sleep(5000);
            }
        }

        // ---------- musicas locais ----------
        // Abre a janela do Explorador do Windows (dialogo moderno de pastas)
        // para a pessoa escolher onde estao as musicas dela. Se cancelar e ja
        // houver uma pasta lembrada valida, carrega ela. Nunca falha calado.
        void EscolherPasta()
        {
            if (dialogoPastaAberto) return;
            dialogoPastaAberto = true;
            try
            {
                TopMost = false;
                Activate();
                BringToFront();
                string escolhida;
                int resultado = SeletorPastaModerno.Mostrar(Handle, pastaMusicas, out escolhida);
                if (resultado == SeletorPastaModerno.FALHOU)
                    resultado = MostrarSeletorClassico(out escolhida);
                if (resultado == SeletorPastaModerno.ESCOLHIDA
                    && !string.IsNullOrEmpty(escolhida) && Directory.Exists(escolhida))
                {
                    pastaMusicas = escolhida;
                    SalvarRegistro();
                    CarregarPasta();
                }
                else if (resultado == SeletorPastaModerno.CANCELADA
                    && musicas.Count == 0
                    && !string.IsNullOrEmpty(pastaMusicas) && Directory.Exists(pastaMusicas))
                {
                    // cancelou, mas ja tinha pasta lembrada valida: usa ela
                    CarregarPasta();
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(this,
                    "Não consegui abrir a janela para escolher a pasta.\n\nDetalhe: " + ex.Message,
                    "DJ ROBY MIX", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            finally
            {
                dialogoPastaAberto = false;
                Activate();
                Invalidate();
            }
        }

        // Reserva: seletor classico, so se o moderno falhar neste Windows.
        int MostrarSeletorClassico(out string escolhida)
        {
            escolhida = null;
            using (FolderBrowserDialog d = new FolderBrowserDialog())
            {
                d.Description = "Escolha a pasta onde estão as suas músicas";
                d.ShowNewFolderButton = false;
                if (!string.IsNullOrEmpty(pastaMusicas) && Directory.Exists(pastaMusicas))
                    d.SelectedPath = pastaMusicas;
                if (d.ShowDialog(this) == DialogResult.OK)
                {
                    escolhida = d.SelectedPath;
                    return SeletorPastaModerno.ESCOLHIDA;
                }
                return SeletorPastaModerno.CANCELADA;
            }
        }

        // ---------- fotinha da lateral ----------
        void EscolherFoto()
        {
            using (OpenFileDialog d = new OpenFileDialog())
            {
                d.Title = "Escolha a sua foto";
                d.Filter = "Imagens (*.png;*.jpg;*.jpeg;*.bmp;*.gif)|*.png;*.jpg;*.jpeg;*.bmp;*.gif|Todos os arquivos (*.*)|*.*";
                d.Multiselect = false;
                if (d.ShowDialog(this) != DialogResult.OK) return; // cancelou a foto: nao pede nome
                bool trocouFoto = false;
                try
                {
                    using (Image original = Image.FromFile(d.FileName))
                    {
                        // recorte quadrado central + reducao para 256x256 (leve no registro)
                        int lado = Math.Min(original.Width, original.Height);
                        Rectangle origem = new Rectangle((original.Width - lado) / 2, (original.Height - lado) / 2, lado, lado);
                        Bitmap reduzida = new Bitmap(256, 256);
                        using (Graphics g = Graphics.FromImage(reduzida))
                        {
                            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                            g.SmoothingMode = SmoothingMode.AntiAlias;
                            g.DrawImage(original, new Rectangle(0, 0, 256, 256), origem, GraphicsUnit.Pixel);
                        }
                        using (MemoryStream ms = new MemoryStream())
                        {
                            ImageCodecInfo jpeg = null;
                            foreach (ImageCodecInfo c in ImageCodecInfo.GetImageEncoders())
                                if (c.FormatID == ImageFormat.Jpeg.Guid) jpeg = c;
                            using (EncoderParameters ep = new EncoderParameters(1))
                            {
                                ep.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 85L);
                                reduzida.Save(ms, jpeg, ep);
                            }
                            fotoUsuarioBase64 = Convert.ToBase64String(ms.ToArray());
                        }
                        if (fotoUsuario != null) fotoUsuario.Dispose();
                        fotoUsuario = reduzida;
                    }
                    SalvarRegistro();
                    status = "Foto atualizada";
                    trocouFoto = true;
                }
                catch { status = "Erro: não consegui usar essa imagem."; }
                Invalidate();
                // Trocou a foto: pede o nome/nick em seguida. Se cancelar
                // a janelinha, a foto nova fica e o nome anterior tambem.
                if (trocouFoto) PedirNomeUsuario();
            }
        }

        // Botao direito na fotinha (ou no nome): volta a foto padrao da
        // radio E limpa o nome/nick, voltando ao estado inicial
        // ("Sua foto"). A dica ao passar o mouse explica isso.
        void RestaurarFotoPadrao()
        {
            if (fotoUsuario != null) { fotoUsuario.Dispose(); fotoUsuario = null; }
            fotoUsuarioBase64 = "";
            nomeUsuario = "";
            SalvarRegistro();
            status = "Foto padrão da rádio restaurada";
            Invalidate();
        }

        // Janelinha PT-BR pedindo o nome/nick, no estilo neon do
        // programa. Chamada depois de trocar a foto e tambem ao clicar
        // no nome ao lado da fotinha (troca so o nome, sem trocar a
        // foto). Campo ja preenchido com o nome atual; Enter salva,
        // Esc cancela. Cancelar mantem o nome anterior. Nome vazio
        // salvo volta a mostrar "Sua foto".
        void PedirNomeUsuario()
        {
            using (Form janela = new Form())
            {
                janela.Text = "Seu nome/nick";
                janela.ClientSize = new Size(400, 216);
                janela.FormBorderStyle = FormBorderStyle.FixedDialog;
                janela.MaximizeBox = false;
                janela.MinimizeBox = false;
                janela.ShowInTaskbar = false;
                janela.StartPosition = FormStartPosition.CenterParent;
                janela.BackColor = Color.FromArgb(16, 10, 38);
                janela.ForeColor = Color.White;
                try { janela.Icon = Icon; } catch { }

                // fotinha atual no cantinho, para a pessoa ver o par
                // foto + nome que vai ficar na lateral
                Image fotoAtual = fotoUsuario != null ? fotoUsuario : capaRadio;
                if (fotoAtual != null)
                {
                    PictureBox previa = new PictureBox();
                    previa.Location = new Point(22, 22);
                    previa.Size = new Size(64, 64);
                    previa.SizeMode = PictureBoxSizeMode.Zoom;
                    previa.BackColor = Color.FromArgb(30, 22, 60);
                    previa.BorderStyle = BorderStyle.FixedSingle;
                    try { previa.Image = new Bitmap(fotoAtual); } catch { }
                    janela.Controls.Add(previa);
                }

                Label titulo = new Label();
                titulo.Text = "Como você quer aparecer?";
                titulo.Font = new Font("Segoe UI", 13f, FontStyle.Bold);
                titulo.ForeColor = Color.White;
                titulo.Location = new Point(100, 24);
                titulo.Size = new Size(282, 28);
                janela.Controls.Add(titulo);

                Label subtitulo = new Label();
                subtitulo.Text = "Digite seu nome ou nick. Ele fica ao lado da sua foto.";
                subtitulo.Font = new Font("Segoe UI", 9.5f);
                subtitulo.ForeColor = Color.FromArgb(205, 195, 240);
                subtitulo.Location = new Point(100, 54);
                subtitulo.Size = new Size(282, 34);
                janela.Controls.Add(subtitulo);

                TextBox campo = new TextBox();
                campo.Text = nomeUsuario;
                campo.MaxLength = 40;
                campo.Font = new Font("Segoe UI", 12f);
                campo.BackColor = Color.FromArgb(30, 22, 60);
                campo.ForeColor = Color.White;
                campo.BorderStyle = BorderStyle.FixedSingle;
                campo.Location = new Point(22, 104);
                campo.Size = new Size(356, 32);
                janela.Controls.Add(campo);

                Button salvar = new Button();
                salvar.Text = "Salvar";
                salvar.Font = new Font("Segoe UI", 10.5f, FontStyle.Bold);
                salvar.ForeColor = Color.White;
                salvar.BackColor = Color.FromArgb(150, 60, 255);
                salvar.FlatStyle = FlatStyle.Flat;
                salvar.FlatAppearance.BorderColor = Color.FromArgb(220, 130, 255);
                salvar.Location = new Point(258, 158);
                salvar.Size = new Size(120, 38);
                salvar.DialogResult = DialogResult.OK;
                janela.Controls.Add(salvar);

                Button cancelar = new Button();
                cancelar.Text = "Cancelar";
                cancelar.Font = new Font("Segoe UI", 10.5f);
                cancelar.ForeColor = Color.FromArgb(220, 212, 250);
                cancelar.BackColor = Color.FromArgb(38, 28, 72);
                cancelar.FlatStyle = FlatStyle.Flat;
                cancelar.FlatAppearance.BorderColor = Color.FromArgb(120, 90, 200);
                cancelar.Location = new Point(128, 158);
                cancelar.Size = new Size(120, 38);
                cancelar.DialogResult = DialogResult.Cancel;
                janela.Controls.Add(cancelar);

                janela.AcceptButton = salvar;   // Enter salva
                janela.CancelButton = cancelar; // Esc cancela
                janela.Shown += delegate { campo.Focus(); campo.SelectAll(); };

                if (janela.ShowDialog(this) == DialogResult.OK)
                {
                    nomeUsuario = (campo.Text ?? "").Trim();
                    if (nomeUsuario.Length > 40) nomeUsuario = nomeUsuario.Substring(0, 40);
                    SalvarRegistro();
                    status = nomeUsuario.Length > 0
                        ? "Foto e nome atualizados: " + nomeUsuario
                        : "Foto atualizada";
                    Invalidate();
                }
                // Cancelar: foto nova fica, nome anterior fica.
            }
        }

        // Varredura recursiva manual, pasta por pasta: uma subpasta sem
        // permissao (ou caminho longo demais) e pulada sem zerar a lista
        // inteira. Antes era Directory.GetFiles(..., AllDirectories) num
        // try unico: qualquer UnauthorizedAccessException no meio fazia a
        // varredura voltar vazia ("nao encontra as musicas").
        // Roda em thread de fundo para nao travar a janela em pasta gigante.
        void CarregarPasta()
        {
            int geracao = ++geracaoVarredura;
            // Trocar de pasta cancela a sequencia anterior: nenhum pulo
            // agendado pode cair numa lista que ja nao e a mesma.
            querTocarLocal = false; puloAgendado = false; falhasLocaisSeguidas = 0;
            musicas.Clear(); indiceLocal = -1; indiceSelecionado = -1; rolagemLista = 0;
            if (string.IsNullOrEmpty(pastaMusicas) || !Directory.Exists(pastaMusicas))
            {
                procurandoMusicas = false;
                resumoPasta = "Escolha uma pasta com suas músicas";
                artistaLocal = resumoPasta;
                Invalidate(); return;
            }
            procurandoMusicas = true;
            resumoPasta = "Procurando músicas...";
            artistaLocal = resumoPasta;
            status = "Procurando músicas na pasta...";
            Invalidate();

            string raiz = pastaMusicas;
            Thread t = new Thread((ThreadStart)delegate
            {
                // TUDO dentro de try/catch: excecao nao tratada em thread de
                // fundo encerra o processo no .NET Framework (era o "fecha
                // quando comeca procurar musicas"). Erro aqui vira mensagem
                // na tela, nunca fecha o programa.
                try
                {
                    List<string> achadas = new List<string>();
                    bool truncou = false;
                    // pilha manual com profundidade (List + remover do
                    // fim): sem recursao (sem estouro de pilha em arvore
                    // profunda), com limite de profundidade/quantidade e
                    // SEM Stack<T>, que nao carrega compilado via mcs no
                    // .NET Framework do Windows (ver ItemPasta acima)
                    List<ItemPasta> pilha = new List<ItemPasta>();
                    pilha.Add(new ItemPasta(raiz, 0));
                    DateTime ultimoAviso = DateTime.MinValue;
                    while (pilha.Count > 0)
                    {
                        if (geracao != geracaoVarredura) return; // trocaram de pasta
                        ItemPasta item = pilha[pilha.Count - 1];
                        pilha.RemoveAt(pilha.Count - 1);
                        string pasta = item.Caminho;
                        int profundidade = item.Profundidade;
                        try
                        {
                            foreach (string arq in Directory.GetFiles(pasta))
                            {
                                string ext = Path.GetExtension(arq);
                                if (ext == null) continue;
                                // Sem extensao (ou .bin/.dat): entra se o
                                // cabecalho do arquivo for de audio mesmo
                                // (musica renomeada sem extensao nao some).
                                bool semExtensaoUtil = ext.Length == 0
                                    || ext.Equals(".bin", StringComparison.OrdinalIgnoreCase)
                                    || ext.Equals(".dat", StringComparison.OrdinalIgnoreCase);
                                if (EhExtensaoAudio(ext) // lista ampla + registro do Windows
                                    || (semExtensaoUtil && DetectarFormatoReal(arq).Length > 0))
                                {
                                    achadas.Add(arq);
                                    if (achadas.Count >= 50000) { truncou = true; break; }
                                }
                            }
                        }
                        catch { /* pasta sem permissao some da varredura, o resto continua */ }
                        if (truncou) break;
                        if (profundidade < 16)
                        {
                            try
                            {
                                foreach (string sub in Directory.GetDirectories(pasta))
                                {
                                    try
                                    {
                                        FileAttributes at = File.GetAttributes(sub);
                                        if ((at & FileAttributes.ReparsePoint) != 0) continue; // atalho/juncao: nao entra em loop
                                    }
                                    catch { continue; }
                                    pilha.Add(new ItemPasta(sub, profundidade + 1));
                                }
                            }
                            catch { }
                        }
                        // andamento na tela, no maximo 2x por segundo, sempre
                        // pela thread da janela (BeginInvoke) — tocar em
                        // controle de outra thread derruba o programa
                        if ((DateTime.Now - ultimoAviso).TotalMilliseconds > 500)
                        {
                            ultimoAviso = DateTime.Now;
                            int parcial = achadas.Count;
                            PostarUI(delegate
                            {
                                if (geracao != geracaoVarredura || !procurandoMusicas) return;
                                resumoPasta = "Procurando músicas... " + parcial + " encontradas até agora";
                                artistaLocal = resumoPasta;
                                Invalidate();
                            });
                        }
                    }
                    // Ordenacao em try/catch PROPRIO: se ela falhar por
                    // qualquer motivo, as musicas encontradas aparecem
                    // mesmo assim (ordenacao simples, ou sem ordenar).
                    // Antes o Sort ficava dentro do try da varredura e um
                    // erro de comparacao ("Falha ao comparar dois
                    // elementos na matriz") descartava a busca inteira,
                    // mesmo com os MP3/M4A ja encontrados.
                    try { achadas.Sort(CompararNatural); }
                    catch
                    {
                        try { achadas.Sort(StringComparer.OrdinalIgnoreCase); }
                        catch { /* mostra sem ordenar, mas mostra */ }
                    }
                    PostarUI(delegate
                    {
                        if (geracao != geracaoVarredura) return;
                        procurandoMusicas = false;
                        musicas = achadas;
                        rolagemLista = 0;
                        indiceSelecionado = musicas.Count > 0 ? 0 : -1;
                        if (musicas.Count == 0)
                        {
                            resumoPasta = "Nenhuma música encontrada nessa pasta (procuro todos os formatos de áudio que este PC reconhece). Confira se escolheu a pasta certa.";
                            status = "Nenhuma música encontrada nessa pasta";
                        }
                        else
                        {
                            resumoPasta = musicas.Count + (musicas.Count == 1 ? " música encontrada" : " músicas encontradas")
                                + (truncou ? " (mostrando as primeiras 50 mil)" : "")
                                + " — clique numa música para tocar";
                            status = resumoPasta;
                        }
                        if (indiceLocal < 0) artistaLocal = resumoPasta;
                        Invalidate();
                    });
                }
                catch (Exception ex)
                {
                    PostarUI(delegate
                    {
                        if (geracao != geracaoVarredura) return;
                        procurandoMusicas = false;
                        resumoPasta = "Não consegui procurar músicas nessa pasta. Tente escolher outra pasta.";
                        status = resumoPasta + " Detalhe: " + ex.Message;
                        artistaLocal = resumoPasta;
                        Invalidate();
                    });
                }
            });
            t.IsBackground = true;
            t.Start();
        }

        // Executa uma acao na thread da janela com seguranca: se a janela
        // ja fechou ou ainda nao tem handle, nao faz nada (sem excecao).
        void PostarUI(MethodInvoker acao)
        {
            try
            {
                if (IsDisposed || !IsHandleCreated) return;
                BeginInvoke(acao);
            }
            catch { /* janela fechando durante a varredura/metadados */ }
        }

        // Ordenacao natural: "faixa 2" antes de "faixa 10".
        // A prova de falha: NUNCA lanca excecao. A versao anterior
        // comparava caractere a caractere com CurrentCultureIgnoreCase
        // (que pode considerar caracteres diferentes "iguais" e gerar
        // ordem inconsistente) e desempatava pelo comprimento total,
        // o que fazia o Sort lancar "Falha ao comparar dois elementos
        // na matriz" e a busca inteira era descartada. Agora:
        // - so digitos ASCII 0-9 entram no trecho numerico;
        // - numeros comparados por comprimento sem zeros a esquerda
        //   + digito a digito (sem int.Parse: sequencia enorme de
        //   digitos no nome nao estoura);
        // - letras comparadas por maiuscula invariante (ordinal, sem
        //   cultura), com desempate deterministico guardado (zeros a
        //   esquerda/caixa) e desempate final ordinal: ordem total e
        //   consistente, que o Sort aceita;
        // - qualquer erro inesperado cai para comparacao ordinal
        //   simples em vez de propagar.
        static int CompararNatural(string a, string b)
        {
            try { return CompararNaturalSeguro(a, b); }
            catch
            {
                try { return string.Compare(a, b, StringComparison.OrdinalIgnoreCase); }
                catch { return 0; }
            }
        }

        static bool EhDigito(char c) { return c >= '0' && c <= '9'; }

        static int CompararNaturalSeguro(string a, string b)
        {
            if (a == null) return b == null ? 0 : -1;
            if (b == null) return 1;
            int ia = 0, ib = 0;
            int desempate = 0; // primeira diferenca "fraca" (zeros/caixa)
            while (ia < a.Length && ib < b.Length)
            {
                char ca = a[ia], cb = b[ib];
                if (EhDigito(ca) && EhDigito(cb))
                {
                    int ja = ia, jb = ib;
                    while (ja < a.Length && EhDigito(a[ja])) ja++;
                    while (jb < b.Length && EhDigito(b[jb])) jb++;
                    // pula zeros a esquerda sem alocar nem parsear
                    int sa = ia, sb = ib;
                    while (sa < ja && a[sa] == '0') sa++;
                    while (sb < jb && b[sb] == '0') sb++;
                    int la = ja - sa, lb = jb - sb; // digitos significativos
                    if (la != lb) return la < lb ? -1 : 1;
                    for (int k = 0; k < la; k++)
                    {
                        if (a[sa + k] != b[sb + k])
                            return a[sa + k] < b[sb + k] ? -1 : 1;
                    }
                    // mesmo valor numerico: menos zeros a esquerda vem
                    // antes, mas so como desempate (o resto do nome manda)
                    if (desempate == 0 && (ja - ia) != (jb - ib))
                        desempate = (ja - ia) < (jb - ib) ? -1 : 1;
                    ia = ja; ib = jb;
                }
                else
                {
                    char ua = char.ToUpperInvariant(ca);
                    char ub = char.ToUpperInvariant(cb);
                    if (ua != ub) return ua < ub ? -1 : 1;
                    if (desempate == 0 && ca != cb)
                        desempate = ca < cb ? -1 : 1;
                    ia++; ib++;
                }
            }
            if (ia < a.Length) return 1;  // b acabou: b vem antes
            if (ib < b.Length) return -1; // a acabou: a vem antes
            if (desempate != 0) return desempate;
            return string.Compare(a, b, StringComparison.Ordinal);
        }

        // Clique manual numa musica: comeca uma sequencia nova, entao a
        // contagem de falhas seguidas zera. O avanco automatico e o pulo
        // de faixa com problema usam TocarLocalInterno direto, sem zerar
        // (e a contagem que segura a trava anti-loop).
        void TocarLocal(int indice)
        {
            falhasLocaisSeguidas = 0;
            puloAgendado = false;
            TocarLocalInterno(indice);
        }

        // Qual e a proxima faixa da sequencia. No fim natural, "repetir
        // esta musica" repete a mesma; numa falha, nunca repete a faixa
        // que acabou de falhar (seria loop) — pula para a seguinte.
        // Retorna -1 quando a lista acabou (repetir desligado).
        int ProximoIndiceAutomatico(bool porFalha)
        {
            if (musicas.Count == 0) return -1;
            if (!porFalha && repetir == 2) return indiceLocal;
            if (musicas.Count == 1) return (!porFalha && repetir == 1) ? 0 : -1;
            if (aleatorio)
            {
                int prox;
                do { prox = sorteio.Next(musicas.Count); } while (prox == indiceLocal);
                return prox;
            }
            if (indiceLocal + 1 < musicas.Count) return indiceLocal + 1;
            if (repetir == 1) return 0; // repetir tudo: volta ao inicio
            if (porFalha && repetir == 2) return 0; // a ultima falhou: segue a lista
            return -1;
        }

        // Fim natural da faixa: comeca a proxima sozinha, sem clique.
        void AvancarAutomatico()
        {
            int prox = ProximoIndiceAutomatico(false);
            if (prox < 0)
            {
                querTocarLocal = false; puloAgendado = false; tocando = false;
                status = "Fim da lista — clique numa música para ouvir de novo";
                Invalidate();
                return;
            }
            TocarLocalInterno(prox);
        }

        // Faixa nao tocou (codec/arquivo): avisa em PT-BR, espera um
        // instante para a pessoa ler e pula para a proxima. Se varias
        // falharem seguidas, para e avisa em vez de varrer a lista
        // inteira em silencio.
        void AgendarPuloPorFalha(string mensagem)
        {
            querTocarLocal = false; tocando = false;
            falhasLocaisSeguidas++;
            int limite = Math.Min(5, Math.Max(1, musicas.Count));
            if (falhasLocaisSeguidas >= limite)
            {
                puloAgendado = false;
                status = mensagem + " Parei de pular automaticamente: várias músicas seguidas não tocaram neste PC. Confira os arquivos/codecs e clique numa música para tentar de novo.";
                Invalidate();
                return;
            }
            int prox = ProximoIndiceAutomatico(true);
            if (prox < 0)
            {
                puloAgendado = false;
                status = mensagem + " Fim da lista.";
                Invalidate();
                return;
            }
            indicePuloAgendado = prox;
            pularFaixaEm = DateTime.Now.AddSeconds(2.5); // sem cascata rapida: da tempo de ler o aviso
            puloAgendado = true;
            status = mensagem + " Pulando para a próxima música...";
            Invalidate();
        }

        // Normaliza o sourceURL do player para comparar caminho COMPLETO
        // (nunca so o nome do arquivo: nomes repetidos/parecidos em pastas
        // diferentes faziam erro da faixa anterior pular a faixa clicada).
        // Aceita caminho puro e file:// escapado. So APIs do .NET 4.0.
        static string NormalizarCaminhoMidia(string fonte)
        {
            try
            {
                if (string.IsNullOrEmpty(fonte)) return "";
                string f = fonte.Trim();
                if (f.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
                {
                    Uri u = new Uri(f);
                    if (u.IsFile) f = u.LocalPath;
                }
                f = f.Replace('/', '\\');
                return Path.GetFullPath(f).TrimEnd(new char[] { '\\' });
            }
            catch { return ""; }
        }

        // Falha ao abrir/tocar a faixa atual: primeiro RETENTA a mesma
        // faixa por caminho alternativo; so pula (com aviso em PT-BR com
        // o nome dela) depois de esgotar as retentativas.
        void FalhaFaixaLocal(string mensagem)
        {
            if (posicaoSequenciaLocal + 1 < sequenciaTentativasLocal.Length
                && !string.IsNullOrEmpty(arquivoLocalAtual) && File.Exists(arquivoLocalAtual))
            {
                posicaoSequenciaLocal++;
                tentativasAberturaLocal = sequenciaTentativasLocal[posicaoSequenciaLocal];
                erroLocalPendente = null;
                faixaLocalTocou = false; maiorPosicaoLocal = 0; posicaoLocal = 0;
                ultimaVezTocandoLocal = DateTime.MinValue;
                // Avisa qual motor/codec esta tentando agora: o WMPlayer
                // recusa alguns MP3 (tag ID3/capa problematica, VBR com
                // cabecalho quebrado, arquivo de outro formato renomeado)
                // que o DirectShow/MCI abrem pelo conteudo, sem mexer no
                // arquivo da pessoa e sem criar arquivo temporario.
                string motor = tentativasAberturaLocal == 3 ? "outro codec do Windows (DirectShow)"
                    : tentativasAberturaLocal == 4 ? "outro codec do Windows (MCI)"
                    : "de novo";
                status = "Não abriu; tentando " + motor + ": \""
                    + Path.GetFileName(arquivoLocalAtual) + "\""
                    + (formatoRealLocal.Length > 0 ? " (" + formatoRealLocal + ")" : "") + "...";
                AbrirFaixaLocalAtual();
                Invalidate();
                return;
            }
            erroLocalPendente = null;
            PararMotorReserva();
            AgendarPuloPorFalha(mensagem);
        }

        // Abre a faixa atual no player conforme a tentativa:
        // 0 = newMedia/currentMedia, 1 = URL caminho puro,
        // 2 = URL file:// escapada (nomes com #, %, espacos, acentos).
        void AbrirFaixaLocalAtual()
        {
            querTocarLocal = true;
            retomouPlayLocal = false;
            inicioFaixaLocal = DateTime.Now;
            inicioTentativaLocal = DateTime.Now;
            ultimaRetentativaPlay = DateTime.Now;
            PararMotorReserva(); // tentativa nova nunca soma dois sons
            if (tentativasAberturaLocal >= 3)
            {
                // Motor reserva: para o WMPlayer antes (ele pode comecar
                // atrasado) e abre pelo DirectShow ou pelo MCI, que usam
                // os codecs instalados no Windows e farejam o conteudo
                // real do arquivo, ignorando extensao/tag problematica.
                try { if (tocador != null) tocador.controls.stop(); } catch { }
                if (volume <= 0) volume = 80;
                bool abriu = tentativasAberturaLocal == 3 ? AbrirDirectShow() : AbrirMci();
                if (!abriu)
                    FalhaFaixaLocal("Não consegui tocar \"" + Path.GetFileName(arquivoLocalAtual)
                        + "\" neste PC (sem codec para o formato ou arquivo com problema).");
                Invalidate();
                return;
            }
            motorLocalAtual = 0;
            if (tocador == null)
            {
                FalhaFaixaLocal("Não consegui tocar \"" + Path.GetFileName(arquivoLocalAtual)
                    + "\" neste PC (sem codec para o formato ou arquivo com problema).");
                return;
            }
            try
            {
                try { tocador.controls.stop(); } catch { }
                if (volume <= 0) volume = 80; // nao tocar mudo sem a pessoa perceber
                try { tocador.settings.mute = false; } catch { }
                try { tocador.settings.volume = volume; } catch { }
                try { tocador.settings.autoStart = true; } catch { }
                try { tocador.error.clearErrorQueue(); } catch { }
                if (tentativasAberturaLocal == 1)
                {
                    tocador.URL = arquivoLocalAtual;
                }
                else if (tentativasAberturaLocal >= 2)
                {
                    tocador.URL = new Uri(arquivoLocalAtual).AbsoluteUri;
                }
                else
                {
                    try
                    {
                        dynamic midia = tocador.newMedia(arquivoLocalAtual);
                        tocador.currentMedia = midia;
                    }
                    catch { tocador.URL = arquivoLocalAtual; }
                }
                tocador.controls.play();
            }
            catch (Exception ex)
            {
                FalhaFaixaLocal("Não consegui tocar \"" + Path.GetFileName(arquivoLocalAtual)
                    + "\" neste PC (" + ex.Message + ").");
            }
        }

        void TocarLocalInterno(int indice)
        {
            if (indice < 0 || indice >= musicas.Count) return;
            puloAgendado = false;
            string arq = musicas[indice];
            modoLocal = true; querTocarRadio = false; estadoRadio = 0;
            indiceLocal = indice;
            indiceSelecionado = indice;
            GarantirItemVisivel(indice);
            tituloLocal = Path.GetFileNameWithoutExtension(arq);
            artistaLocal = "Minhas Músicas";
            // tags/capa isoladas: tag corrompida nunca impede a reproducao
            // nem deixa a capa da faixa anterior na tela.
            try
            {
                string t, a; Image capa;
                LerTags(arq, out t, out a, out capa);
                if (!string.IsNullOrEmpty(t)) tituloLocal = t;
                if (!string.IsNullOrEmpty(a)) artistaLocal = a;
                if (capaLocal != null) { capaLocal.Dispose(); capaLocal = null; }
                // Pre-escalada 1x para o tamanho grande do player: o
                // cache da cena so blita, sem redimensionar a cada quadro.
                capaLocal = capa != null ? CobrirPara(capa, 330, 330) : null;
            }
            catch
            {
                if (capaLocal != null) { capaLocal.Dispose(); capaLocal = null; }
            }
            versaoCapaLocal++;
            duracaoLocal = 0; posicaoLocal = 0;
            faixaLocalTocou = false; maiorPosicaoLocal = 0;
            ultimaVezTocandoLocal = DateTime.MinValue;
            arquivoLocalAtual = Path.GetFullPath(arq);
            if (!File.Exists(arq))
            {
                AgendarPuloPorFalha("Não achei o arquivo \"" + Path.GetFileName(arq) + "\" (foi movido ou apagado?).");
                return;
            }
            // Formato REAL pelo cabecalho (magic bytes), nao so pela
            // extensao: arquivo renomeado errado (FLAC/OGG/AAC chamado
            // .mp3) o WMPlayer costuma recusar pela extensao; os motores
            // reserva abrem pelo conteudo, entao eles vao primeiro.
            // Sem WMPlayer no PC, as musicas locais tocam pelos motores
            // reserva (so a radio precisa do WMPlayer).
            formatoRealLocal = DetectarFormatoReal(arquivoLocalAtual);
            extensaoDivergenteLocal = formatoRealLocal.Length > 0
                && !ExtensaoCompativelComFormato(formatoRealLocal, Path.GetExtension(arq));
            if (tocador == null)
                sequenciaTentativasLocal = new int[] { 3, 4 };
            else if (extensaoDivergenteLocal)
                sequenciaTentativasLocal = new int[] { 3, 4, 0, 1, 2 };
            else
                sequenciaTentativasLocal = new int[] { 0, 1, 2, 3, 4 };
            posicaoSequenciaLocal = 0;
            tentativasAberturaLocal = sequenciaTentativasLocal[0];
            status = "Abrindo a música...";
            erroLocalPendente = null;
            AbrirFaixaLocalAtual();
            Invalidate();
        }

        // ---------- formato real (magic bytes) + motores reserva ----------
        // Por que alguns MP3 nao abriam no WMPlayer: tag ID3/capa
        // problematica, cabecalho VBR quebrado, lixo antes do primeiro
        // frame, ou o arquivo nem ser MP3 (FLAC/OGG/AAC renomeado para
        // .mp3) — o WMPlayer decide muito pela extensao e recusa. Os
        // motores reserva abaixo (DirectShow e MCI, do proprio Windows,
        // sem biblioteca externa e sem arquivo temporario) abrem pelo
        // conteudo e usam TODOS os codecs/filtros instalados no PC
        // (inclui pacotes que a pessoa ja tenha, ex.: LAV/K-Lite), o que
        // amplia de verdade a lista de formatos que tocam. O arquivo da
        // pessoa nunca e alterado.

        static byte[] LerInicioArquivo(string arq, int maximo)
        {
            try
            {
                using (FileStream fs = new FileStream(arq, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    int tam = (int)Math.Min(maximo, fs.Length);
                    byte[] d = new byte[tam];
                    int lidos = 0;
                    while (lidos < tam)
                    {
                        int n = fs.Read(d, lidos, tam - lidos);
                        if (n <= 0) break;
                        lidos += n;
                    }
                    if (lidos < tam) Array.Resize(ref d, lidos);
                    return d;
                }
            }
            catch { return new byte[0]; }
        }

        // Frame MPEG de audio (MP3/MP2/MP1) valido neste deslocamento?
        static bool EhFrameMpeg(byte[] d, int i)
        {
            if (i + 4 > d.Length) return false;
            if (d[i] != 0xFF || (d[i + 1] & 0xE0) != 0xE0) return false;
            int versao = (d[i + 1] >> 3) & 3;
            int camada = (d[i + 1] >> 1) & 3;
            int bitrate = (d[i + 2] >> 4) & 15;
            int amostragem = (d[i + 2] >> 2) & 3;
            return versao != 1 && camada != 0 && bitrate != 0 && bitrate != 15 && amostragem != 3;
        }

        // Frame AAC ADTS (sync de 12 bits, camada sempre 00).
        static bool EhFrameAdts(byte[] d, int i)
        {
            if (i + 4 > d.Length) return false;
            return d[i] == 0xFF && (d[i + 1] & 0xF6) == 0xF0;
        }

        static bool ContemAscii(byte[] d, int limite, string texto)
        {
            int max = Math.Min(limite, d.Length) - texto.Length;
            for (int i = 0; i <= max; i++)
            {
                bool igual = true;
                for (int j = 0; j < texto.Length; j++)
                    if (d[i + j] != (byte)texto[j]) { igual = false; break; }
                if (igual) return true;
            }
            return false;
        }

        // Detecta o formato pelo cabecalho. Retorna "" se desconhecido.
        // So le o inicio do arquivo; nunca lanca excecao.
        static string DetectarFormatoReal(string arq)
        {
            try
            {
                byte[] d = LerInicioArquivo(arq, 65536);
                if (d.Length < 4) return "";
                string cab4 = TextoAscii(d, 0, 4);
                if (cab4 == "fLaC") return "FLAC";
                if (cab4 == "OggS")
                {
                    if (ContemAscii(d, 4096, "OpusHead")) return "OPUS";
                    if (ContemAscii(d, 4096, "vorbis")) return "OGG";
                    if (ContemAscii(d, 4096, "fLaC")) return "FLAC";
                    if (ContemAscii(d, 4096, "Speex")) return "SPX";
                    return "OGG";
                }
                if ((cab4 == "RIFF" || cab4 == "RIFX" || cab4 == "RF64")
                    && d.Length >= 12 && TextoAscii(d, 8, 4) == "WAVE") return "WAV";
                if (cab4 == "FORM" && d.Length >= 12
                    && (TextoAscii(d, 8, 4) == "AIFF" || TextoAscii(d, 8, 4) == "AIFC")) return "AIFF";
                if (d.Length >= 12 && TextoAscii(d, 4, 4) == "ftyp")
                {
                    string marca = TextoAscii(d, 8, 4);
                    if (marca.StartsWith("3gp") || marca.StartsWith("3g2")) return "3GP";
                    if (marca == "qt  ") return "MOV";
                    return "M4A"; // M4A/M4B/mp42/isom/avc1: familia MP4
                }
                if (GuidIgual(d, 0, GuidAsfCabecalho)) return "WMA";
                if (cab4 == "MThd") return "MIDI";
                if (cab4 == "#!AM") return "AMR";
                if (cab4 == "MAC ") return "APE";
                if (cab4 == "wvpk") return "WV";
                if (cab4 == "MPCK" || TextoAscii(d, 0, 3) == "MP+") return "MPC";
                if (cab4 == ".RMF") return "RA";
                if (cab4 == "caff") return "CAF";
                if (cab4 == ".snd") return "AU";
                if (ContemAscii(d, 32, "Creative Voice File")) return "VOC";
                if (d[0] == 0x1A && d[1] == 0x45 && d[2] == 0xDF && d[3] == 0xA3) return "MKV";
                if (d[0] == 0x0B && d[1] == 0x77) return "AC3";
                if ((d[0] == 0x7F && d[1] == 0xFE && d[2] == 0x80 && d[3] == 0x01)
                    || (d[0] == 0xFE && d[1] == 0x7F && d[2] == 0x01 && d[3] == 0x80)) return "DTS";
                if (d[0] == 0x47 && d.Length > 188 && d[188] == 0x47) return "TS";
                if (TextoAscii(d, 0, 3) == "ID3")
                {
                    // Tag ID3: o audio vem depois dela. Se houver frame
                    // AAC logo apos a tag, e AAC com tag; senao, MP3
                    // (mesmo que a tag esteja problematica: quem decide
                    // e o motor, abrindo o mesmo arquivo).
                    if (d.Length >= 10)
                    {
                        int tamTag = ((d[6] & 0x7F) << 21) | ((d[7] & 0x7F) << 14)
                            | ((d[8] & 0x7F) << 7) | (d[9] & 0x7F);
                        int inicioAudio = 10 + tamTag + ((d[5] & 0x10) != 0 ? 10 : 0);
                        if (inicioAudio < d.Length && EhFrameAdts(d, inicioAudio)) return "AAC";
                    }
                    return "MP3";
                }
                if (EhFrameAdts(d, 0)) return "AAC";
                if (EhFrameMpeg(d, 0)) return "MP3";
                // Lixo antes do primeiro frame (MP3 mal gerado): procura
                // frames MPEG consistentes no inicio do arquivo.
                int frames = 0;
                for (int i = 0; i + 4 <= d.Length && frames < 3; i++)
                    if (EhFrameMpeg(d, i)) { frames++; i += 100; }
                if (frames >= 3) return "MP3";
                return "";
            }
            catch { return ""; }
        }

        // A extensao combina com o formato real? (familias equivalentes
        // contam como compativeis: .ogg pode ser Vorbis/Opus/FLAC etc.)
        static bool ExtensaoCompativelComFormato(string formato, string ext)
        {
            if (string.IsNullOrEmpty(formato)) return true;
            if (string.IsNullOrEmpty(ext)) return false;
            ext = ext.ToLowerInvariant();
            string grupo;
            switch (formato)
            {
                case "MP3": grupo = ".mp3 .mp2 .mp1 .mpa .m2a .mpga"; break;
                case "FLAC": grupo = ".flac .fla .ogg .oga"; break;
                case "OPUS": grupo = ".opus .ogg .oga .webm .weba .mka"; break;
                case "OGG": grupo = ".ogg .oga .ogx .opus .spx"; break;
                case "SPX": grupo = ".spx .ogg .oga"; break;
                case "WAV": grupo = ".wav .wave .rf64 .bwf .w64"; break;
                case "AIFF": grupo = ".aif .aiff .aifc"; break;
                case "M4A": grupo = ".m4a .m4b .m4p .m4r .alac .mp4 .m4v .mov .aac .3gp .3gpp .3g2 .3ga"; break;
                case "3GP": grupo = ".3gp .3gpp .3g2 .3ga .mp4 .m4a"; break;
                case "MOV": grupo = ".mov .mp4 .m4v .m4a"; break;
                case "WMA": grupo = ".wma .asf .wmv"; break;
                case "AAC": grupo = ".aac .adts .latm .loas .m4a .mp4"; break;
                case "MIDI": grupo = ".mid .midi .kar .rmi"; break;
                case "AMR": grupo = ".amr .awb .3ga"; break;
                case "APE": grupo = ".ape"; break;
                case "WV": grupo = ".wv"; break;
                case "MPC": grupo = ".mpc .mpp .mp+"; break;
                case "RA": grupo = ".ra .ram"; break;
                case "CAF": grupo = ".caf"; break;
                case "AU": grupo = ".au .snd"; break;
                case "VOC": grupo = ".voc"; break;
                case "MKV": grupo = ".mkv .mka .webm .weba"; break;
                case "AC3": grupo = ".ac3 .eac3 .a52"; break;
                case "DTS": grupo = ".dts .dtshd"; break;
                case "TS": grupo = ".ts .m2ts .mts"; break;
                default: return true;
            }
            return (" " + grupo + " ").IndexOf(" " + ext + " ", StringComparison.Ordinal) >= 0;
        }

        // ----- motor reserva 1: DirectShow (filtros/codecs do Windows) -----
        bool AbrirDirectShow()
        {
            try
            {
                Type tipo = Type.GetTypeFromCLSID(new Guid("E436EBB3-524F-11CE-9F53-0020AF0BA770"));
                if (tipo == null) return false;
                grafoDS = (IGraphBuilderDS)Activator.CreateInstance(tipo);
                // RenderFile monta o grafo farejando o conteudo e usando
                // qualquer filtro/codec DirectShow instalado no PC.
                int hr = grafoDS.RenderFile(arquivoLocalAtual, null);
                if (hr < 0) { LiberarDirectShow(); return false; }
                // Arquivo com video nao pode abrir janela de video solta:
                // so o som interessa aqui.
                try
                {
                    IVideoWindowDS janelaVideo = grafoDS as IVideoWindowDS;
                    if (janelaVideo != null)
                    {
                        try { janelaVideo.put_AutoShow(0); } catch { }
                        try { janelaVideo.put_Visible(0); } catch { }
                        try { Marshal.ReleaseComObject(janelaVideo); } catch { }
                    }
                }
                catch { }
                controleDS = grafoDS as IMediaControlDS;
                buscaDS = grafoDS as IMediaSeekingDS;
                audioDS = grafoDS as IBasicAudioDS;
                eventoDS = grafoDS as IMediaEventExDS;
                if (controleDS == null) { LiberarDirectShow(); return false; }
                AplicarVolumeReserva();
                if (buscaDS != null)
                {
                    long dur;
                    if (buscaDS.GetDuration(out dur) >= 0 && dur > 0)
                        duracaoLocal = dur / 10000000.0;
                }
                hr = controleDS.Run();
                if (hr < 0) { LiberarDirectShow(); return false; }
                motorLocalAtual = 1;
                reservaTocando = true; reservaPausada = false;
                reservaUltimaPosicao = -1;
                reservaUltimoAvancoPosicao = DateTime.Now;
                status = "Abrindo a música...";
                return true;
            }
            catch { LiberarDirectShow(); return false; }
        }

        void LiberarDirectShow()
        {
            try { if (controleDS != null) controleDS.Stop(); } catch { }
            try { if (eventoDS != null) Marshal.ReleaseComObject(eventoDS); } catch { }
            try { if (audioDS != null) Marshal.ReleaseComObject(audioDS); } catch { }
            try { if (buscaDS != null) Marshal.ReleaseComObject(buscaDS); } catch { }
            try { if (controleDS != null) Marshal.ReleaseComObject(controleDS); } catch { }
            try { if (grafoDS != null) Marshal.ReleaseComObject(grafoDS); } catch { }
            eventoDS = null; audioDS = null; buscaDS = null; controleDS = null; grafoDS = null;
        }

        // ----- motor reserva 2: MCI do winmm (codecs legados ACM/VFW) -----
        [DllImport("winmm.dll", CharSet = CharSet.Unicode)]
        static extern int mciSendString(string comando, StringBuilder retorno,
            int tamanhoRetorno, IntPtr hwndCallback);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        static extern int GetShortPathName(string caminhoLongo,
            StringBuilder caminhoCurto, int tamanho);

        static int ComandoMci(string comando)
        {
            try { return mciSendString(comando, null, 0, IntPtr.Zero); }
            catch { return -1; }
        }

        static string ConsultarMci(string comando)
        {
            try
            {
                StringBuilder sb = new StringBuilder(256);
                if (mciSendString(comando, sb, sb.Capacity, IntPtr.Zero) != 0) return "";
                return sb.ToString().Trim();
            }
            catch { return ""; }
        }

        void FecharMci()
        {
            ComandoMci("close " + AliasMci);
            mciAberto = false;
        }

        // Tipo de dispositivo MCI pelo formato REAL: forcar o tipo faz o
        // MCI ignorar a extensao errada e usar o codec certo.
        string TipoMciDoFormato()
        {
            switch (formatoRealLocal)
            {
                case "MIDI": return "sequencer";
                case "WAV": case "AIFF": case "AU": case "VOC": return "waveaudio";
                default: return "mpegvideo"; // MP3/AAC/WMA/MP4/FLAC/OGG... via DirectShow
            }
        }

        bool AbrirMci()
        {
            try
            {
                FecharMci();
                // Candidatos: caminho normal e caminho curto 8.3 (alguns
                // codecs legados tropecam em caminho longo/com acento).
                List<string> caminhos = new List<string>();
                caminhos.Add(arquivoLocalAtual);
                try
                {
                    StringBuilder curto = new StringBuilder(1024);
                    if (GetShortPathName(arquivoLocalAtual, curto, curto.Capacity) > 0
                        && curto.ToString() != arquivoLocalAtual)
                        caminhos.Add(curto.ToString());
                }
                catch { }
                string tipo = TipoMciDoFormato();
                string[] tipos = tipo.Length > 0 ? new string[] { tipo, "" } : new string[] { "" };
                foreach (string caminho in caminhos)
                {
                    foreach (string t in tipos)
                    {
                        FecharMci();
                        string comando = "open \"" + caminho + "\""
                            + (t.Length > 0 ? " type " + t : "")
                            + " alias " + AliasMci;
                        if (ComandoMci(comando) != 0) continue;
                        mciAberto = true;
                        ComandoMci("set " + AliasMci + " time format milliseconds");
                        AplicarVolumeReserva();
                        if (ComandoMci("play " + AliasMci) != 0) { FecharMci(); continue; }
                        motorLocalAtual = 2;
                        reservaTocando = true; reservaPausada = false;
                        reservaUltimaPosicao = -1;
                        reservaUltimoAvancoPosicao = DateTime.Now;
                        long durMs;
                        if (long.TryParse(ConsultarMci("status " + AliasMci + " length"), out durMs) && durMs > 0)
                            duracaoLocal = durMs / 1000.0;
                        status = "Abrindo a música...";
                        return true;
                    }
                }
                FecharMci();
                return false;
            }
            catch { try { FecharMci(); } catch { } return false; }
        }

        // ----- controles comuns dos motores reserva -----
        void PararMotorReserva()
        {
            if (motorLocalAtual == 1) LiberarDirectShow();
            else if (motorLocalAtual == 2) FecharMci();
            else { LiberarDirectShow(); if (mciAberto) FecharMci(); }
            motorLocalAtual = 0;
            reservaTocando = false;
            reservaPausada = false;
        }

        void PausarMotorReserva()
        {
            try
            {
                if (motorLocalAtual == 1 && controleDS != null) controleDS.Pause();
                else if (motorLocalAtual == 2 && mciAberto) ComandoMci("pause " + AliasMci);
            }
            catch { }
            reservaTocando = false;
            reservaPausada = true;
        }

        void RetomarMotorReserva()
        {
            try
            {
                // Play depois do fim: recomeca do inicio.
                if (duracaoLocal > 0 && posicaoLocal >= duracaoLocal - 0.5)
                {
                    BuscarMotorReserva(0);
                    posicaoLocal = 0; maiorPosicaoLocal = 0; faixaLocalTocou = false;
                }
                if (motorLocalAtual == 1 && controleDS != null) controleDS.Run();
                else if (motorLocalAtual == 2 && mciAberto)
                {
                    if (ComandoMci("resume " + AliasMci) != 0)
                        ComandoMci("play " + AliasMci);
                }
            }
            catch { }
            reservaTocando = true;
            reservaPausada = false;
            reservaUltimoAvancoPosicao = DateTime.Now;
        }

        void BuscarMotorReserva(double segundos)
        {
            try
            {
                if (motorLocalAtual == 1 && buscaDS != null)
                {
                    long pos = (long)(Math.Max(0, segundos) * 10000000.0);
                    long parada = 0;
                    buscaDS.SetPositions(ref pos, 1, ref parada, 0); // 1 = absoluto
                }
                else if (motorLocalAtual == 2 && mciAberto)
                {
                    bool estavaTocando = reservaTocando && !reservaPausada;
                    ComandoMci("seek " + AliasMci + " to "
                        + ((long)(Math.Max(0, segundos) * 1000.0)).ToString());
                    if (estavaTocando) ComandoMci("play " + AliasMci);
                }
            }
            catch { }
            reservaUltimaPosicao = segundos;
            reservaUltimoAvancoPosicao = DateTime.Now;
        }

        void AplicarVolumeReserva()
        {
            try
            {
                if (audioDS != null)
                {
                    // IBasicAudio: 0 = maximo, -10000 = mudo (escala log).
                    int v = volume <= 0 ? -10000
                        : (int)Math.Round(2000.0 * Math.Log10(volume / 100.0));
                    if (v < -10000) v = -10000;
                    if (v > 0) v = 0;
                    audioDS.put_Volume(v);
                }
            }
            catch { }
            try
            {
                if (mciAberto)
                    ComandoMci("setaudio " + AliasMci + " volume to " + (volume * 10).ToString());
            }
            catch { }
        }

        // Vigia do motor reserva no relogio: posicao/duracao para a
        // barrinha, fim natural -> proxima da lista, falha -> retenta
        // pelo proximo motor ou pula com aviso (mesmas regras do WMP).
        void ProcessarMotorReserva(DateTime agora)
        {
            if (puloAgendado && agora >= pularFaixaEm)
            {
                int proxPulo = indicePuloAgendado;
                puloAgendado = false;
                TocarLocalInterno(proxPulo);
                return;
            }
            bool tocandoAgora = false;
            bool parado = false;
            bool fimPorEvento = false;
            bool erroPorEvento = false;
            double pos = posicaoLocal;
            try
            {
                if (motorLocalAtual == 1)
                {
                    if (eventoDS != null)
                    {
                        int codigo; IntPtr p1, p2;
                        int guarda = 0;
                        while (guarda++ < 20
                            && eventoDS.GetEvent(out codigo, out p1, out p2, 0) >= 0)
                        {
                            if (codigo == 1) fimPorEvento = true;        // EC_COMPLETE
                            else if (codigo == 3 || codigo == 14) erroPorEvento = true; // EC_ERRORABORT / EC_STREAM_ERROR_STOPPED
                            try { eventoDS.FreeEventParams(codigo, p1, p2); } catch { }
                        }
                    }
                    int estadoDS;
                    if (controleDS != null && controleDS.GetState(0, out estadoDS) >= 0)
                    {
                        tocandoAgora = estadoDS == 2; // State_Running
                        parado = estadoDS == 0;       // State_Stopped
                    }
                    if (buscaDS != null)
                    {
                        long dur, atual;
                        if (buscaDS.GetDuration(out dur) >= 0 && dur > 0)
                            duracaoLocal = dur / 10000000.0;
                        if (buscaDS.GetCurrentPosition(out atual) >= 0 && atual >= 0)
                            pos = atual / 10000000.0;
                    }
                }
                else if (motorLocalAtual == 2 && mciAberto)
                {
                    string modo = ConsultarMci("status " + AliasMci + " mode");
                    tocandoAgora = modo == "playing";
                    parado = modo == "stopped";
                    long posMs, durMs;
                    if (long.TryParse(ConsultarMci("status " + AliasMci + " position"), out posMs) && posMs >= 0)
                        pos = posMs / 1000.0;
                    if (long.TryParse(ConsultarMci("status " + AliasMci + " length"), out durMs) && durMs > 0)
                        duracaoLocal = durMs / 1000.0;
                }
            }
            catch { }
            if (!arrastandoProgresso) posicaoLocal = pos;
            if (pos > maiorPosicaoLocal) maiorPosicaoLocal = pos;
            if (Math.Abs(pos - reservaUltimaPosicao) > 0.05)
            {
                reservaUltimaPosicao = pos;
                reservaUltimoAvancoPosicao = agora;
            }
            tocando = tocandoAgora && !reservaPausada;
            double desdeTentativa = (agora - inicioTentativaLocal).TotalSeconds;
            string nomeFaixa = indiceLocal >= 0 && indiceLocal < musicas.Count
                ? Path.GetFileName(musicas[indiceLocal]) : Path.GetFileName(arquivoLocalAtual);
            if (tocandoAgora && querTocarLocal)
            {
                erroLocalPendente = null;
                faixaLocalTocou = true;
                ultimaVezTocandoLocal = agora;
                if (pos >= 2 || (duracaoLocal > 0 && maiorPosicaoLocal >= duracaoLocal - 1))
                    falhasLocaisSeguidas = 0;
                status = "Tocando suas músicas";
            }
            bool pertoDoFim = duracaoLocal > 0
                && (maiorPosicaoLocal >= duracaoLocal - 1.5 || pos >= duracaoLocal - 1.5);
            bool fimNatural = fimPorEvento
                || (parado && faixaLocalTocou && (pertoDoFim || duracaoLocal <= 0));
            if (fimNatural && faixaLocalTocou)
            {
                tocando = false;
                reservaTocando = false;
                if (querTocarLocal) AvancarAutomatico(); // toca todas em sequencia
                return;
            }
            if (!querTocarLocal || reservaPausada) return;
            if (erroPorEvento && desdeTentativa > 1)
            {
                FalhaFaixaLocal("Não consegui tocar \"" + nomeFaixa
                    + "\" neste PC (sem codec para o formato ou arquivo com problema).");
            }
            else if (parado && !faixaLocalTocou && desdeTentativa > 2.5)
            {
                FalhaFaixaLocal("Não consegui tocar \"" + nomeFaixa
                    + "\" neste PC (sem codec para o formato ou arquivo com problema).");
            }
            else if (!faixaLocalTocou && desdeTentativa > 10)
            {
                FalhaFaixaLocal("Não consegui tocar \"" + nomeFaixa
                    + "\" neste PC (sem codec para o formato ou arquivo com problema).");
            }
            else if (faixaLocalTocou && tocandoAgora
                && (agora - reservaUltimoAvancoPosicao).TotalSeconds > 20
                && !pertoDoFim)
            {
                FalhaFaixaLocal("\"" + nomeFaixa + "\" parou antes do fim neste PC.");
            }
        }

        // ---------- tags e capa (thumb) das musicas locais ----------
        // Parser manual, sem biblioteca externa, sempre isolado em
        // try/catch: capa/tag com problema nunca impede a reproducao
        // nem trava a troca de faixa. Formatos com capa embutida:
        // MP3 (ID3v2.2 PIC, v2.3/v2.4 APIC, APEv2), FLAC (PICTURE e
        // comentario Vorbis), M4A/MP4 (atomo covr), OGG/OPUS
        // (METADATA_BLOCK_PICTURE), WMA/ASF (WM/Picture), WAV/AIFF
        // (ID3 embutido). Sem capa embutida, procura imagem na mesma
        // pasta (cover.jpg, folder.jpg, mesmo nome da musica etc.).
        class InfoMusica
        {
            public string Titulo;
            public string Artista;
            public Image Capa;
        }

        class CandidataCapa
        {
            public byte[] Dados;
            public int Tipo; // 3 = capa da frente (preferida), 0 = outra
            public int Ordem;
        }

        void LerTags(string arq, out string titulo, out string artista, out Image capa)
        {
            InfoMusica info = LerInfoMusica(arq);
            titulo = info.Titulo;
            artista = info.Artista;
            capa = info.Capa;
        }

        static InfoMusica LerInfoMusica(string arq)
        {
            InfoMusica info = new InfoMusica();
            List<CandidataCapa> candidatas = new List<CandidataCapa>();
            try
            {
                using (FileStream fs = new FileStream(arq, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    byte[] cab = LerBytes(fs, 0, 16);
                    if (cab.Length >= 4 && cab[0] == 'f' && cab[1] == 'L' && cab[2] == 'a' && cab[3] == 'C')
                        LerFlac(fs, info, candidatas);
                    else if (cab.Length >= 3 && cab[0] == 'I' && cab[1] == 'D' && cab[2] == '3')
                    {
                        LerId3(fs, 0, info, candidatas);
                        if (candidatas.Count == 0) LerRodapeApeId3(fs, info, candidatas);
                    }
                    else if (cab.Length >= 4 && cab[0] == 'O' && cab[1] == 'g' && cab[2] == 'g' && cab[3] == 'S')
                        LerOgg(fs, info, candidatas);
                    else if (cab.Length >= 12 && ((TextoAscii(cab, 0, 4) == "RIFF" || TextoAscii(cab, 0, 4) == "RIFX")
                        && TextoAscii(cab, 8, 4) == "WAVE"))
                        LerWav(fs, cab, info, candidatas);
                    else if (cab.Length >= 12 && TextoAscii(cab, 0, 4) == "FORM"
                        && (TextoAscii(cab, 8, 4) == "AIFF" || TextoAscii(cab, 8, 4) == "AIFC"))
                        LerAiff(fs, info, candidatas);
                    else if (cab.Length >= 16 && GuidIgual(cab, 0, GuidAsfCabecalho))
                        LerAsf(fs, info, candidatas);
                    else if (EhMp4(cab, arq))
                        LerAtomosMp4(fs, 0, fs.Length, 0, false, info, candidatas);
                    else
                    {
                        // MP3 e afins: ID3 pode estar depois de lixo no
                        // comeco, no rodape (3DI) ou em tag APEv2.
                        long posId3 = ProcurarId3NoInicio(fs);
                        if (posId3 >= 0) LerId3(fs, posId3, info, candidatas);
                        if (candidatas.Count == 0) LerRodapeApeId3(fs, info, candidatas);
                    }
                }
            }
            catch { /* tag/capa nunca quebram a reproducao */ }
            try { info.Capa = DecodificarMelhorCapa(candidatas); }
            catch { info.Capa = null; }
            if (info.Capa == null)
            {
                try { info.Capa = LerCapaDaPasta(arq); }
                catch { info.Capa = null; }
            }
            return info;
        }

        static bool EhMp4(byte[] cab, string arq)
        {
            if (cab.Length >= 8)
            {
                string tipo = TextoAscii(cab, 4, 4);
                if (tipo == "ftyp" || tipo == "moov" || tipo == "mdat" || tipo == "free"
                    || tipo == "skip" || tipo == "wide" || tipo == "pnot" || tipo == "styp")
                    return true;
            }
            string ext = Path.GetExtension(arq ?? "").ToLowerInvariant();
            return ext == ".m4a" || ext == ".m4b" || ext == ".m4p" || ext == ".mp4"
                || ext == ".m4v" || ext == ".mov" || ext == ".3gp" || ext == ".3gpp" || ext == ".3g2";
        }

        // ----- utilidades de leitura binaria (sempre com limite) -----
        static byte[] LerBytes(Stream s, long posicao, int tamanho)
        {
            if (tamanho <= 0) return new byte[0];
            byte[] d = new byte[tamanho];
            try
            {
                s.Position = posicao;
                int lidos = 0;
                while (lidos < tamanho)
                {
                    int n = s.Read(d, lidos, tamanho - lidos);
                    if (n <= 0) break;
                    lidos += n;
                }
                if (lidos < tamanho) Array.Resize(ref d, lidos);
            }
            catch { return new byte[0]; }
            return d;
        }

        static string TextoAscii(byte[] d, int ini, int tam)
        {
            if (d == null || ini < 0 || ini + tam > d.Length) return "";
            return Encoding.ASCII.GetString(d, ini, tam);
        }

        static int U16LE(byte[] d, int p)
        {
            if (p < 0 || p + 2 > d.Length) return 0;
            return d[p] | (d[p + 1] << 8);
        }

        static int U16BE(byte[] d, int p)
        {
            if (p < 0 || p + 2 > d.Length) return 0;
            return (d[p] << 8) | d[p + 1];
        }

        static long U32LE(byte[] d, int p)
        {
            if (p < 0 || p + 4 > d.Length) return 0;
            return (long)d[p] | ((long)d[p + 1] << 8) | ((long)d[p + 2] << 16) | ((long)d[p + 3] << 24);
        }

        static long U32BE(byte[] d, int p)
        {
            if (p < 0 || p + 4 > d.Length) return 0;
            return ((long)d[p] << 24) | ((long)d[p + 1] << 16) | ((long)d[p + 2] << 8) | d[p + 3];
        }

        static long U64LE(byte[] d, int p)
        {
            if (p < 0 || p + 8 > d.Length) return 0;
            return U32LE(d, p) | (U32LE(d, p + 4) << 32);
        }

        static long U64BE(byte[] d, int p)
        {
            if (p < 0 || p + 8 > d.Length) return 0;
            return (U32BE(d, p) << 32) | U32BE(d, p + 4);
        }

        static int Syncsafe(byte[] d, int p)
        {
            if (p < 0 || p + 4 > d.Length) return -1;
            if ((d[p] & 0x80) != 0 || (d[p + 1] & 0x80) != 0
                || (d[p + 2] & 0x80) != 0 || (d[p + 3] & 0x80) != 0) return -1;
            return ((d[p] & 0x7f) << 21) | ((d[p + 1] & 0x7f) << 14)
                | ((d[p + 2] & 0x7f) << 7) | (d[p + 3] & 0x7f);
        }

        static string TextoLimpo(string txt)
        {
            if (string.IsNullOrEmpty(txt)) return null;
            // valores multiplos vem separados por \0: fica o primeiro
            string[] partes = txt.Split('\0');
            for (int i = 0; i < partes.Length; i++)
            {
                string t = partes[i].Trim(' ', '\t', '\r', '\n', '\ufeff');
                if (t.Length > 0) return t;
            }
            return null;
        }

        static void AdicionarCandidata(List<CandidataCapa> lista, byte[] dados, int ini, int tam, int tipo)
        {
            if (dados == null || tam <= 0 || tam > 20 * 1024 * 1024) return;
            if (ini < 0 || ini + tam > dados.Length) return;
            byte[] copia = new byte[tam];
            Array.Copy(dados, ini, copia, 0, tam);
            CandidataCapa c = new CandidataCapa();
            c.Dados = copia;
            c.Tipo = tipo;
            c.Ordem = lista.Count;
            lista.Add(c);
        }

        static Image DecodificarImagem(byte[] dados)
        {
            if (dados == null || dados.Length == 0 || dados.Length > 20 * 1024 * 1024) return null;
            try
            {
                using (MemoryStream ms = new MemoryStream(dados))
                using (Image img = Image.FromStream(ms))
                {
                    if (img.Width <= 0 || img.Height <= 0) return null;
                    if (img.Width > 10000 || img.Height > 10000) return null;
                    if ((long)img.Width * img.Height > 50000000L) return null;
                    // copia: a imagem original depende do stream
                    return new Bitmap(img);
                }
            }
            catch { return null; }
        }

        static Image DecodificarMelhorCapa(List<CandidataCapa> candidatas)
        {
            // preferencia: capa da frente (3), depois generica (0),
            // depois as demais na ordem em que apareceram
            for (int rodada = 0; rodada < 3; rodada++)
            {
                for (int i = 0; i < candidatas.Count; i++)
                {
                    int tipo = candidatas[i].Tipo;
                    bool nesta = rodada == 0 ? tipo == 3 : rodada == 1 ? tipo == 0 : (tipo != 3 && tipo != 0);
                    if (!nesta) continue;
                    Image img = DecodificarImagem(candidatas[i].Dados);
                    if (img != null) return img;
                }
            }
            return null;
        }

        // ----- ID3v2 (MP3, WAV/AIFF embutido) -----
        static long ProcurarId3NoInicio(Stream fs)
        {
            try
            {
                int tam = (int)Math.Min(fs.Length, 64 * 1024);
                byte[] d = LerBytes(fs, 0, tam);
                for (int i = 0; i + 10 <= d.Length; i++)
                {
                    if (d[i] == 'I' && d[i + 1] == 'D' && d[i + 2] == '3'
                        && d[i + 3] >= 2 && d[i + 3] <= 4 && Syncsafe(d, i + 6) >= 0)
                        return i;
                }
            }
            catch { }
            return -1;
        }

        static void LerId3(Stream fs, long inicio, InfoMusica info, List<CandidataCapa> candidatas)
        {
            try
            {
                byte[] cab = LerBytes(fs, inicio, 10);
                if (cab.Length < 10 || cab[0] != 'I' || cab[1] != 'D' || cab[2] != '3') return;
                int versao = cab[3];
                if (versao < 2 || versao > 4) return;
                int flags = cab[5];
                int tamanho = Syncsafe(cab, 6);
                if (tamanho < 0) return;
                long fimTag = Math.Min(fs.Length, inicio + 10 + tamanho);
                bool dessincronizar = (flags & 0x80) != 0;
                if (tamanho <= 32 * 1024 * 1024)
                {
                    byte[] dados = LerBytes(fs, inicio + 10, (int)Math.Min(tamanho, fimTag - inicio - 10));
                    if (dessincronizar) dados = DesfazerUnsync(dados, 0, dados.Length);
                    LerQuadrosId3(dados, versao, flags, info, candidatas);
                }
                else
                {
                    // Tag gigante: le quadro a quadro pulando o que nao
                    // interessa, sem carregar tudo na memoria.
                    LerQuadrosId3Fluxo(fs, inicio + 10, fimTag, versao, flags, dessincronizar, info, candidatas);
                }
            }
            catch { }
        }

        static byte[] DesfazerUnsync(byte[] d, int ini, int tam)
        {
            // unsynchronisation: FF 00 volta a ser FF
            MemoryStream ms = new MemoryStream(tam);
            for (int i = ini; i < ini + tam; i++)
            {
                ms.WriteByte(d[i]);
                if (d[i] == 0xFF && i + 1 < ini + tam && d[i + 1] == 0x00) i++;
            }
            return ms.ToArray();
        }

        static void LerQuadrosId3(byte[] dados, int versao, int flagsTag, InfoMusica info, List<CandidataCapa> candidatas)
        {
            int pos = 0;
            // cabecalho estendido
            if (versao >= 3 && (flagsTag & 0x40) != 0 && dados.Length >= 4)
            {
                if (versao == 4)
                {
                    int tamExt = Syncsafe(dados, 0);
                    if (tamExt >= 6) pos = tamExt; // tamanho inclui ele mesmo
                }
                else
                {
                    long tamExt = U32BE(dados, 0);
                    if (tamExt >= 6 && tamExt < dados.Length) pos = 4 + (int)tamExt;
                }
            }
            int cabQuadro = versao == 2 ? 6 : 10;
            while (pos + cabQuadro <= dados.Length)
            {
                string id;
                long tamLongo;
                int flagsQuadro = 0;
                if (versao == 2)
                {
                    id = TextoAscii(dados, pos, 3);
                    tamLongo = (dados[pos + 3] << 16) | (dados[pos + 4] << 8) | dados[pos + 5];
                }
                else
                {
                    id = TextoAscii(dados, pos, 4);
                    tamLongo = versao == 4 ? Syncsafe(dados, pos + 4) : U32BE(dados, pos + 4);
                    flagsQuadro = U16BE(dados, pos + 8);
                }
                if (id.Trim('\0', ' ').Length == 0) break; // padding
                if (tamLongo < 0) break;
                int ini = pos + cabQuadro;
                long disponivel = dados.Length - ini;
                if (disponivel < 0) break;
                // quadro maior que a tag (encoder torto): usa o que tem
                int tam = (int)Math.Min(tamLongo, disponivel);
                ProcessarQuadroId3(id, dados, ini, tam, versao, flagsQuadro, info, candidatas);
                if (tamLongo > disponivel) break;
                pos = ini + (int)tamLongo;
            }
        }

        static void LerQuadrosId3Fluxo(Stream fs, long pos, long fim, int versao, int flagsTag,
            bool dessincronizarTag, InfoMusica info, List<CandidataCapa> candidatas)
        {
            if (versao >= 3 && (flagsTag & 0x40) != 0)
            {
                byte[] ext = LerBytes(fs, pos, 4);
                if (ext.Length == 4)
                {
                    if (versao == 4) { int t = Syncsafe(ext, 0); if (t >= 6) pos += t; }
                    else { long t = U32BE(ext, 0); if (t >= 6) pos += 4 + t; }
                }
            }
            int cabQuadro = versao == 2 ? 6 : 10;
            while (pos + cabQuadro <= fim)
            {
                byte[] cab = LerBytes(fs, pos, cabQuadro);
                if (cab.Length < cabQuadro) break;
                string id;
                long tamLongo;
                int flagsQuadro = 0;
                if (versao == 2)
                {
                    id = TextoAscii(cab, 0, 3);
                    tamLongo = (cab[3] << 16) | (cab[4] << 8) | cab[5];
                }
                else
                {
                    id = TextoAscii(cab, 0, 4);
                    tamLongo = versao == 4 ? Syncsafe(cab, 4) : U32BE(cab, 4);
                    flagsQuadro = U16BE(cab, 8);
                }
                if (id.Trim('\0', ' ').Length == 0 || tamLongo < 0) break;
                long ini = pos + cabQuadro;
                long tam = Math.Min(tamLongo, fim - ini);
                bool interessa = id == "APIC" || id == "PIC" || id == "TIT2" || id == "TPE1"
                    || id == "TT2" || id == "TP1";
                if (interessa && tam > 0 && tam <= 20 * 1024 * 1024)
                {
                    byte[] dados = LerBytes(fs, ini, (int)tam);
                    if (dessincronizarTag) dados = DesfazerUnsync(dados, 0, dados.Length);
                    ProcessarQuadroId3(id, dados, 0, dados.Length, versao, flagsQuadro, info, candidatas);
                }
                if (tamLongo > fim - ini) break;
                pos = ini + tamLongo;
            }
        }

        static void ProcessarQuadroId3(string id, byte[] d, int ini, int tam, int versao,
            int flagsQuadro, InfoMusica info, List<CandidataCapa> candidatas)
        {
            try
            {
                if (tam <= 0) return;
                int p = ini;
                int fim = ini + tam;
                if (versao == 4)
                {
                    int enc = flagsQuadro & 0xFF;
                    if ((enc & 0x08) != 0 || (enc & 0x04) != 0) return; // comprimido/criptografado
                    if ((enc & 0x40) != 0) p++; // group identity
                    if ((enc & 0x01) != 0) p += 4; // data length indicator
                    if (p >= fim) return;
                    if ((enc & 0x02) != 0) // unsync do quadro
                    {
                        byte[] limpo = DesfazerUnsync(d, p, fim - p);
                        ProcessarQuadroId3(id, limpo, 0, limpo.Length, 3, 0, info, candidatas);
                        return;
                    }
                }
                if (id == "TIT2" || id == "TT2")
                {
                    if (info.Titulo == null) info.Titulo = LerTextoId3(d, p, fim - p);
                }
                else if (id == "TPE1" || id == "TP1")
                {
                    if (info.Artista == null) info.Artista = LerTextoId3(d, p, fim - p);
                }
                else if (id == "APIC") LerApic(d, p, fim - p, candidatas);
                else if (id == "PIC") LerPicV22(d, p, fim - p, candidatas);
            }
            catch { }
        }

        static string LerTextoId3(byte[] d, int ini, int tam)
        {
            if (tam < 2 || ini < 0 || ini + tam > d.Length) return null;
            int cod = d[ini];
            string txt;
            try
            {
                if (cod == 1) txt = Encoding.Unicode.GetString(d, ini + 1, tam - 1);
                else if (cod == 2) txt = Encoding.BigEndianUnicode.GetString(d, ini + 1, tam - 1);
                else if (cod == 3) txt = Encoding.UTF8.GetString(d, ini + 1, tam - 1);
                else txt = Encoding.GetEncoding(28591).GetString(d, ini + 1, tam - 1);
            }
            catch { return null; }
            return TextoLimpo(txt);
        }

        // pula a descricao terminada conforme a codificacao; devolve a
        // posicao da imagem ou -1
        static int PularDescricao(byte[] d, int p, int fim, int codificacao)
        {
            if (codificacao == 1 || codificacao == 2)
            {
                int q = p;
                while (q + 1 < fim && !(d[q] == 0 && d[q + 1] == 0)) q += 2;
                return q + 2 <= fim ? q + 2 : -1;
            }
            while (p < fim && d[p] != 0) p++;
            return p < fim ? p + 1 : -1;
        }

        static void LerApic(byte[] d, int ini, int tam, List<CandidataCapa> candidatas)
        {
            int fim = ini + tam;
            if (tam < 4) return;
            int codificacao = d[ini];
            int p = ini + 1;
            int iniMime = p;
            while (p < fim && d[p] != 0) p++;
            if (p >= fim) return;
            string mime = TextoAscii(d, iniMime, p - iniMime);
            p++; // \0 do mime
            if (p >= fim) return;
            int tipo = d[p]; p++;
            p = PularDescricao(d, p, fim, codificacao);
            if (p < 0 || p >= fim) return;
            if (mime == "-->") return; // link externo, nao e imagem
            AdicionarCandidata(candidatas, d, p, fim - p, tipo);
        }

        static void LerPicV22(byte[] d, int ini, int tam, List<CandidataCapa> candidatas)
        {
            int fim = ini + tam;
            if (tam < 6) return;
            int codificacao = d[ini];
            // formato de 3 letras (JPG/PNG/BMP/GIF) em ini+1..ini+3
            int tipo = d[ini + 4];
            int p = PularDescricao(d, ini + 5, fim, codificacao);
            if (p < 0 || p >= fim) return;
            AdicionarCandidata(candidatas, d, p, fim - p, tipo);
        }

        // ID3 no rodape (3DI) e tag APEv2 (capa "Cover Art (Front)")
        static void LerRodapeApeId3(Stream fs, InfoMusica info, List<CandidataCapa> candidatas)
        {
            try
            {
                long fim = fs.Length;
                // ID3v1 no fim nao tem capa, mas pode esconder o rodape
                if (fim >= 128)
                {
                    byte[] v1 = LerBytes(fs, fim - 128, 3);
                    if (v1.Length == 3 && v1[0] == 'T' && v1[1] == 'A' && v1[2] == 'G') fim -= 128;
                }
                if (fim >= 10)
                {
                    byte[] rodape = LerBytes(fs, fim - 10, 10);
                    if (rodape.Length == 10 && rodape[0] == '3' && rodape[1] == 'D' && rodape[2] == 'I')
                    {
                        int tam = Syncsafe(rodape, 6);
                        long inicioTag = fim - 10 - tam - 10;
                        if (tam >= 0 && inicioTag >= 0)
                        {
                            LerId3(fs, inicioTag, info, candidatas);
                            if (candidatas.Count > 0) return;
                        }
                    }
                }
                if (fim < 32) return;
                byte[] ape = LerBytes(fs, fim - 32, 32);
                if (ape.Length < 32 || TextoAscii(ape, 0, 8) != "APETAGEX") return;
                long tamTag = U32LE(ape, 12); // itens + rodape, sem cabecalho
                long itens = U32LE(ape, 16);
                if (tamTag < 32 || tamTag > 32 * 1024 * 1024 || itens <= 0 || itens > 1000) return;
                long inicioItens = fim - tamTag;
                if (inicioItens < 0) return;
                byte[] dados = LerBytes(fs, inicioItens, (int)(tamTag - 32));
                int p = 0;
                for (int i = 0; i < itens && p + 8 <= dados.Length; i++)
                {
                    long tamValor = U32LE(dados, p);
                    p += 8; // tamanho + flags
                    int iniChave = p;
                    while (p < dados.Length && dados[p] != 0) p++;
                    if (p >= dados.Length) break;
                    string chave = TextoAscii(dados, iniChave, p - iniChave);
                    p++;
                    if (tamValor < 0 || p + tamValor > dados.Length) break;
                    string chaveBaixa = chave.ToLowerInvariant();
                    if (chaveBaixa.StartsWith("cover art"))
                    {
                        int q = p;
                        while (q < p + tamValor && dados[q] != 0) q++; // nome do arquivo
                        q++;
                        if (q < p + tamValor)
                            AdicionarCandidata(candidatas, dados, q, (int)(p + tamValor - q),
                                chaveBaixa.Contains("back") ? 4 : 3);
                    }
                    else if (chaveBaixa == "title" && info.Titulo == null)
                        info.Titulo = TextoLimpo(Encoding.UTF8.GetString(dados, p, (int)tamValor));
                    else if (chaveBaixa == "artist" && info.Artista == null)
                        info.Artista = TextoLimpo(Encoding.UTF8.GetString(dados, p, (int)tamValor));
                    p += (int)tamValor;
                }
            }
            catch { }
        }

        // ----- FLAC e comentario Vorbis (FLAC/OGG/OPUS) -----
        static void LerFlac(Stream fs, InfoMusica info, List<CandidataCapa> candidatas)
        {
            try
            {
                long pos = 4;
                for (int bloco = 0; bloco < 100 && pos + 4 <= fs.Length; bloco++)
                {
                    byte[] h = LerBytes(fs, pos, 4);
                    if (h.Length < 4) return;
                    bool ultimo = (h[0] & 0x80) != 0;
                    int tipo = h[0] & 0x7f;
                    long tam = ((long)h[1] << 16) | ((long)h[2] << 8) | h[3];
                    long ini = pos + 4;
                    if (tam < 0 || ini + tam > fs.Length) tam = Math.Max(0, fs.Length - ini);
                    if ((tipo == 6 || tipo == 4) && tam > 0 && tam <= 20 * 1024 * 1024)
                    {
                        byte[] d = LerBytes(fs, ini, (int)tam);
                        if (tipo == 6) LerBlocoPicture(d, 0, d.Length, candidatas);
                        else LerComentarioVorbis(d, 0, d.Length, info, candidatas);
                    }
                    pos = ini + tam;
                    if (ultimo) return;
                }
            }
            catch { }
        }

        static void LerBlocoPicture(byte[] d, int ini, int tam, List<CandidataCapa> candidatas)
        {
            try
            {
                int fim = ini + tam;
                int p = ini;
                if (p + 4 > fim) return;
                int tipo = (int)U32BE(d, p); p += 4;
                if (p + 4 > fim) return;
                long mimeTam = U32BE(d, p); p += 4;
                if (mimeTam < 0 || p + mimeTam > fim) return;
                string mime = TextoAscii(d, p, (int)mimeTam); p += (int)mimeTam;
                if (p + 4 > fim) return;
                long descTam = U32BE(d, p); p += 4;
                if (descTam < 0 || p + descTam > fim) return;
                p += (int)descTam;
                p += 16; // largura, altura, profundidade, cores
                if (p + 4 > fim) return;
                long imgTam = U32BE(d, p); p += 4;
                if (imgTam <= 0 || p + imgTam > fim) return;
                if (mime == "-->") return;
                AdicionarCandidata(candidatas, d, p, (int)imgTam, tipo);
            }
            catch { }
        }

        static void LerComentarioVorbis(byte[] d, int ini, int tam, InfoMusica info, List<CandidataCapa> candidatas)
        {
            try
            {
                int fim = ini + tam;
                int p = ini;
                if (p + 4 > fim) return;
                long vendedorTam = U32LE(d, p); p += 4;
                if (vendedorTam < 0 || p + vendedorTam > fim) return;
                p += (int)vendedorTam;
                if (p + 4 > fim) return;
                long conta = U32LE(d, p); p += 4;
                if (conta < 0 || conta > 10000) return;
                for (int i = 0; i < conta && p + 4 <= fim; i++)
                {
                    long itemTam = U32LE(d, p); p += 4;
                    if (itemTam < 0 || p + itemTam > fim) return;
                    string item = Encoding.UTF8.GetString(d, p, (int)itemTam);
                    p += (int)itemTam;
                    int igual = item.IndexOf('=');
                    if (igual <= 0) continue;
                    string chave = item.Substring(0, igual).Trim().ToUpperInvariant();
                    string valor = item.Substring(igual + 1);
                    if (chave == "TITLE" && info.Titulo == null) info.Titulo = TextoLimpo(valor);
                    else if (chave == "ARTIST" && info.Artista == null) info.Artista = TextoLimpo(valor);
                    else if (chave == "METADATA_BLOCK_PICTURE")
                    {
                        try
                        {
                            byte[] bloco = Convert.FromBase64String(valor.Trim());
                            LerBlocoPicture(bloco, 0, bloco.Length, candidatas);
                        }
                        catch { }
                    }
                    else if (chave == "COVERART")
                    {
                        try
                        {
                            byte[] img = Convert.FromBase64String(valor.Trim());
                            AdicionarCandidata(candidatas, img, 0, img.Length, 3);
                        }
                        catch { }
                    }
                }
            }
            catch { }
        }

        static void LerOgg(Stream fs, InfoMusica info, List<CandidataCapa> candidatas)
        {
            // Remonta os pacotes Ogg (a capa em base64 pode atravessar
            // varias paginas) ate achar o comentario Vorbis/OpusTags.
            try
            {
                long pos = 0;
                long serial = -1;
                MemoryStream pacote = new MemoryStream();
                int pacotes = 0;
                for (int pagina = 0; pagina < 10000 && pos + 27 <= fs.Length; pagina++)
                {
                    byte[] h = LerBytes(fs, pos, 27);
                    if (h.Length < 27 || TextoAscii(h, 0, 4) != "OggS") return;
                    long serialPagina = U32LE(h, 14);
                    int segmentos = h[26];
                    byte[] tabela = LerBytes(fs, pos + 27, segmentos);
                    if (tabela.Length < segmentos) return;
                    long dadosIni = pos + 27 + segmentos;
                    long dadosTam = 0;
                    for (int i = 0; i < segmentos; i++) dadosTam += tabela[i];
                    if (serial < 0) serial = serialPagina;
                    if (serialPagina == serial)
                    {
                        long cursor = dadosIni;
                        for (int i = 0; i < segmentos; i++)
                        {
                            int seg = tabela[i];
                            if (seg > 0)
                            {
                                if (pacote.Length + seg > 24 * 1024 * 1024) return;
                                byte[] trecho = LerBytes(fs, cursor, seg);
                                pacote.Write(trecho, 0, trecho.Length);
                            }
                            cursor += seg;
                            if (seg < 255) // fim do pacote
                            {
                                byte[] p = pacote.ToArray();
                                pacote.SetLength(0);
                                pacotes++;
                                if (ProcessarPacoteOgg(p, info, candidatas)) return;
                                if (pacotes > 10) return;
                            }
                        }
                    }
                    pos = dadosIni + dadosTam;
                }
            }
            catch { }
        }

        static bool ProcessarPacoteOgg(byte[] p, InfoMusica info, List<CandidataCapa> candidatas)
        {
            try
            {
                if (p.Length > 7 && p[0] == 0x03 && TextoAscii(p, 1, 6) == "vorbis")
                {
                    LerComentarioVorbis(p, 7, p.Length - 7, info, candidatas);
                    return true;
                }
                if (p.Length > 8 && TextoAscii(p, 0, 8) == "OpusTags")
                {
                    LerComentarioVorbis(p, 8, p.Length - 8, info, candidatas);
                    return true;
                }
            }
            catch { }
            return false;
        }

        // ----- M4A/MP4 (atomo covr) -----
        static void LerAtomosMp4(Stream fs, long ini, long fim, int profundidade, bool dentroIlst,
            InfoMusica info, List<CandidataCapa> candidatas)
        {
            if (profundidade > 8) return;
            long pos = ini;
            int guarda = 0;
            while (pos + 8 <= fim && guarda++ < 10000)
            {
                byte[] h = LerBytes(fs, pos, 16);
                if (h.Length < 8) return;
                long tam = U32BE(h, 0);
                string tipo = Encoding.GetEncoding(28591).GetString(h, 4, 4);
                long cab = 8;
                if (tam == 1)
                {
                    if (h.Length < 16) return;
                    tam = U64BE(h, 8);
                    cab = 16;
                }
                else if (tam == 0) tam = fim - pos;
                if (tam < cab || pos + tam > fim + cab) return;
                long dadosIni = pos + cab;
                long dadosFim = Math.Min(fim, pos + tam);
                if (tipo == "moov" || tipo == "udta" || tipo == "trak" || tipo == "mdia"
                    || tipo == "minf" || tipo == "stbl" || tipo == "edts" || tipo == "dinf")
                    LerAtomosMp4(fs, dadosIni, dadosFim, profundidade + 1, false, info, candidatas);
                else if (tipo == "meta")
                    LerAtomosMp4(fs, dadosIni + 4, dadosFim, profundidade + 1, false, info, candidatas);
                else if (tipo == "ilst")
                    LerAtomosMp4(fs, dadosIni, dadosFim, profundidade + 1, true, info, candidatas);
                else if (dentroIlst && (tipo == "covr" || tipo == "\u00a9nam" || tipo == "\u00a9ART" || tipo == "aART"))
                    LerItemIlst(fs, dadosIni, dadosFim, tipo, info, candidatas);
                pos += tam;
            }
        }

        static void LerItemIlst(Stream fs, long ini, long fim, string tipoItem,
            InfoMusica info, List<CandidataCapa> candidatas)
        {
            long pos = ini;
            int guarda = 0;
            while (pos + 8 <= fim && guarda++ < 100)
            {
                byte[] h = LerBytes(fs, pos, 8);
                if (h.Length < 8) return;
                long tam = U32BE(h, 0);
                string tipo = TextoAscii(h, 4, 4);
                if (tam < 8 || pos + tam > fim + 8) return;
                long dadosIni = pos + 8;
                long dadosFim = Math.Min(fim, pos + tam);
                if (tipo == "data" && dadosFim - dadosIni >= 8)
                {
                    byte[] cabData = LerBytes(fs, dadosIni, 8);
                    long tipoDado = U32BE(cabData, 0) & 0xFFFFFF;
                    long valorIni = dadosIni + 8;
                    long valorTam = dadosFim - valorIni;
                    if (tipoItem == "covr")
                    {
                        if (valorTam > 0 && valorTam <= 20 * 1024 * 1024)
                        {
                            byte[] img = LerBytes(fs, valorIni, (int)valorTam);
                            AdicionarCandidata(candidatas, img, 0, img.Length, 3);
                        }
                    }
                    else if (valorTam > 0 && valorTam <= 1024 * 1024)
                    {
                        byte[] txt = LerBytes(fs, valorIni, (int)valorTam);
                        string valor;
                        try
                        {
                            valor = tipoDado == 2
                                ? Encoding.BigEndianUnicode.GetString(txt)
                                : Encoding.UTF8.GetString(txt);
                        }
                        catch { valor = null; }
                        valor = TextoLimpo(valor);
                        if (tipoItem == "\u00a9nam" && info.Titulo == null) info.Titulo = valor;
                        else if ((tipoItem == "\u00a9ART" || tipoItem == "aART") && info.Artista == null)
                            info.Artista = valor;
                    }
                }
                pos += tam;
            }
        }

        // ----- WAV / AIFF (ID3 embutido) -----
        static void LerWav(Stream fs, byte[] cab, InfoMusica info, List<CandidataCapa> candidatas)
        {
            bool grande = TextoAscii(cab, 0, 4) == "RIFX";
            long pos = 12;
            int guarda = 0;
            while (pos + 8 <= fs.Length && guarda++ < 10000)
            {
                byte[] h = LerBytes(fs, pos, 8);
                if (h.Length < 8) return;
                string id = TextoAscii(h, 0, 4);
                long tam = grande ? U32BE(h, 4) : U32LE(h, 4);
                if (tam < 0) return;
                long ini = pos + 8;
                if ((id == "id3 " || id == "ID3 ") && tam > 0 && tam <= 32 * 1024 * 1024)
                {
                    byte[] d = LerBytes(fs, ini, (int)Math.Min(tam, fs.Length - ini));
                    using (MemoryStream ms = new MemoryStream(d))
                        LerId3(ms, 0, info, candidatas);
                }
                else if (id == "LIST" && tam > 4 && tam <= 1024 * 1024)
                {
                    byte[] d = LerBytes(fs, ini, (int)Math.Min(tam, fs.Length - ini));
                    if (d.Length >= 4 && TextoAscii(d, 0, 4) == "INFO")
                        LerInfoRiff(d, grande, info);
                }
                pos = ini + tam + (tam % 2);
            }
        }

        static void LerInfoRiff(byte[] d, bool grande, InfoMusica info)
        {
            int p = 4;
            while (p + 8 <= d.Length)
            {
                string id = TextoAscii(d, p, 4);
                long tam = grande ? U32BE(d, p + 4) : U32LE(d, p + 4);
                if (tam < 0 || p + 8 + tam > d.Length + 8) return;
                int ini = p + 8;
                int t = (int)Math.Min(tam, d.Length - ini);
                if (t > 0)
                {
                    string valor = TextoLimpo(Encoding.GetEncoding(28591).GetString(d, ini, t));
                    if (id == "INAM" && info.Titulo == null) info.Titulo = valor;
                    else if (id == "IART" && info.Artista == null) info.Artista = valor;
                }
                p = ini + (int)tam + (int)(tam % 2);
            }
        }

        static void LerAiff(Stream fs, InfoMusica info, List<CandidataCapa> candidatas)
        {
            long pos = 12;
            int guarda = 0;
            while (pos + 8 <= fs.Length && guarda++ < 10000)
            {
                byte[] h = LerBytes(fs, pos, 8);
                if (h.Length < 8) return;
                string id = TextoAscii(h, 0, 4);
                long tam = U32BE(h, 4);
                if (tam < 0) return;
                long ini = pos + 8;
                if (id == "ID3 " && tam > 0 && tam <= 32 * 1024 * 1024)
                {
                    byte[] d = LerBytes(fs, ini, (int)Math.Min(tam, fs.Length - ini));
                    using (MemoryStream ms = new MemoryStream(d))
                        LerId3(ms, 0, info, candidatas);
                }
                else if ((id == "NAME" || id == "AUTH") && tam > 0 && tam <= 1024 * 1024)
                {
                    byte[] d = LerBytes(fs, ini, (int)Math.Min(tam, fs.Length - ini));
                    string valor = TextoLimpo(Encoding.GetEncoding(28591).GetString(d));
                    if (id == "NAME" && info.Titulo == null) info.Titulo = valor;
                    else if (id == "AUTH" && info.Artista == null) info.Artista = valor;
                }
                pos = ini + tam + (tam % 2);
            }
        }

        // ----- WMA/ASF (WM/Picture) -----
        static readonly byte[] GuidAsfCabecalho = {
            0x30,0x26,0xB2,0x75,0x8E,0x66,0xCF,0x11,0xA6,0xD9,0x00,0xAA,0x00,0x62,0xCE,0x6C };
        static readonly byte[] GuidAsfConteudo = {
            0x33,0x26,0xB2,0x75,0x8E,0x66,0xCF,0x11,0xA6,0xD9,0x00,0xAA,0x00,0x62,0xCE,0x6C };
        static readonly byte[] GuidAsfConteudoEstendido = {
            0x40,0xA4,0xD0,0xD2,0x07,0xE3,0xD2,0x11,0x97,0xF0,0x00,0xA0,0xC9,0x5E,0xA8,0x50 };
        static readonly byte[] GuidAsfExtensaoCabecalho = {
            0xB5,0x03,0xBF,0x5F,0x2E,0xA9,0xCF,0x11,0x8E,0xE3,0x00,0xC0,0x0C,0x20,0x53,0x65 };
        static readonly byte[] GuidAsfMetadados = {
            0xEA,0xCB,0xF8,0xC5,0xAF,0x5B,0x77,0x48,0x84,0x67,0xAA,0x8C,0x44,0xFA,0x4C,0xCA };
        static readonly byte[] GuidAsfBibliotecaMetadados = {
            0x94,0x1C,0x23,0x44,0x98,0x94,0xD1,0x49,0xA1,0x41,0x1D,0x13,0x4E,0x45,0x70,0x54 };

        static bool GuidIgual(byte[] d, int ini, byte[] guid)
        {
            if (d == null || ini < 0 || ini + 16 > d.Length) return false;
            for (int i = 0; i < 16; i++) if (d[ini + i] != guid[i]) return false;
            return true;
        }

        static void LerAsf(Stream fs, InfoMusica info, List<CandidataCapa> candidatas)
        {
            byte[] cab = LerBytes(fs, 0, 30);
            if (cab.Length < 30 || !GuidIgual(cab, 0, GuidAsfCabecalho)) return;
            long tamCabecalho = U64LE(cab, 16);
            long fim = tamCabecalho > 30 ? Math.Min(fs.Length, tamCabecalho) : fs.Length;
            LerObjetosAsf(fs, 30, fim, 0, info, candidatas);
        }

        static void LerObjetosAsf(Stream fs, long ini, long fim, int profundidade,
            InfoMusica info, List<CandidataCapa> candidatas)
        {
            if (profundidade > 3) return;
            long pos = ini;
            int guarda = 0;
            while (pos + 24 <= fim && guarda++ < 1000)
            {
                byte[] h = LerBytes(fs, pos, 24);
                if (h.Length < 24) return;
                long tam = U64LE(h, 16);
                if (tam < 24 || pos + tam > fim + 24) return;
                long dadosIni = pos + 24;
                long dadosTam = Math.Min(tam - 24, fim - dadosIni);
                if (GuidIgual(h, 0, GuidAsfExtensaoCabecalho) && dadosTam > 22)
                    LerObjetosAsf(fs, dadosIni + 22, dadosIni + dadosTam, profundidade + 1, info, candidatas);
                else if (dadosTam > 0 && dadosTam <= 24 * 1024 * 1024
                    && (GuidIgual(h, 0, GuidAsfConteudo) || GuidIgual(h, 0, GuidAsfConteudoEstendido)
                        || GuidIgual(h, 0, GuidAsfMetadados) || GuidIgual(h, 0, GuidAsfBibliotecaMetadados)))
                {
                    byte[] d = LerBytes(fs, dadosIni, (int)dadosTam);
                    if (GuidIgual(h, 0, GuidAsfConteudo)) LerConteudoAsf(d, info);
                    else if (GuidIgual(h, 0, GuidAsfConteudoEstendido)) LerConteudoEstendidoAsf(d, info, candidatas);
                    else LerMetadadosAsf(d, info, candidatas);
                }
                pos += tam;
            }
        }

        static string TextoUnicodeAsf(byte[] d, int ini, int tam)
        {
            if (tam <= 0 || ini < 0 || ini + tam > d.Length) return null;
            try { return TextoLimpo(Encoding.Unicode.GetString(d, ini, tam)); }
            catch { return null; }
        }

        static void LerConteudoAsf(byte[] d, InfoMusica info)
        {
            if (d.Length < 10) return;
            int[] tamanhos = new int[5];
            for (int i = 0; i < 5; i++) tamanhos[i] = U16LE(d, i * 2);
            int p = 10;
            for (int i = 0; i < 5; i++)
            {
                string valor = TextoUnicodeAsf(d, p, tamanhos[i]);
                if (i == 0 && info.Titulo == null) info.Titulo = valor;
                else if (i == 1 && info.Artista == null) info.Artista = valor;
                p += tamanhos[i];
                if (p > d.Length) return;
            }
        }

        static void LerConteudoEstendidoAsf(byte[] d, InfoMusica info, List<CandidataCapa> candidatas)
        {
            if (d.Length < 2) return;
            int conta = U16LE(d, 0);
            int p = 2;
            for (int i = 0; i < conta && p + 2 <= d.Length; i++)
            {
                int nomeTam = U16LE(d, p); p += 2;
                string nome = TextoUnicodeAsf(d, p, nomeTam); p += nomeTam;
                if (p + 4 > d.Length) return;
                int tipoDado = U16LE(d, p); p += 2;
                int valorTam = U16LE(d, p); p += 2;
                if (p + valorTam > d.Length) return;
                ProcessarAtributoWma(nome, tipoDado, d, p, valorTam, info, candidatas);
                p += valorTam;
            }
        }

        static void LerMetadadosAsf(byte[] d, InfoMusica info, List<CandidataCapa> candidatas)
        {
            if (d.Length < 2) return;
            int conta = U16LE(d, 0);
            int p = 2;
            for (int i = 0; i < conta && p + 12 <= d.Length; i++)
            {
                // reservado/idioma(2) + fluxo(2) + nomeTam(2) + tipo(2) + valorTam(4)
                int nomeTam = U16LE(d, p + 4);
                int tipoDado = U16LE(d, p + 6);
                long valorTam = U32LE(d, p + 8);
                p += 12;
                string nome = TextoUnicodeAsf(d, p, nomeTam); p += nomeTam;
                if (valorTam < 0 || p + valorTam > d.Length) return;
                ProcessarAtributoWma(nome, tipoDado, d, p, (int)valorTam, info, candidatas);
                p += (int)valorTam;
            }
        }

        static void ProcessarAtributoWma(string nome, int tipoDado, byte[] d, int ini, int tam,
            InfoMusica info, List<CandidataCapa> candidatas)
        {
            if (string.IsNullOrEmpty(nome)) return;
            string n = nome.Trim();
            if (n.Equals("WM/Picture", StringComparison.OrdinalIgnoreCase))
            {
                // tipo(1) + tamanho(4) + mime UTF-16\0 + descricao UTF-16\0 + imagem
                if (tam < 6) return;
                int tipo = d[ini];
                int p = ini + 5;
                int fim = ini + tam;
                p = PularDescricao(d, p, fim, 1);
                if (p < 0) return;
                p = PularDescricao(d, p, fim, 1);
                if (p < 0 || p >= fim) return;
                AdicionarCandidata(candidatas, d, p, fim - p, tipo);
            }
            else if (tipoDado == 0)
            {
                string valor = TextoUnicodeAsf(d, ini, tam);
                if (n.Equals("WM/Title", StringComparison.OrdinalIgnoreCase) && info.Titulo == null)
                    info.Titulo = valor;
                else if ((n.Equals("WM/Author", StringComparison.OrdinalIgnoreCase)
                    || n.Equals("WM/AlbumArtist", StringComparison.OrdinalIgnoreCase)) && info.Artista == null)
                    info.Artista = valor;
            }
        }

        // ----- imagem na mesma pasta (fallback) -----
        static Image LerCapaDaPasta(string arq)
        {
            try
            {
                string pasta = Path.GetDirectoryName(Path.GetFullPath(arq));
                string nomeBase = Path.GetFileNameWithoutExtension(arq);
                string[] nomes = { nomeBase, "cover", "folder", "front", "album", "albumart", "AlbumArtSmall" };
                string[] extensoes = { ".jpg", ".jpeg", ".png", ".bmp", ".gif" };
                for (int i = 0; i < nomes.Length; i++)
                {
                    for (int j = 0; j < extensoes.Length; j++)
                    {
                        string caminho = Path.Combine(pasta, nomes[i] + extensoes[j]);
                        try
                        {
                            if (!File.Exists(caminho)) continue;
                            FileInfo fi = new FileInfo(caminho);
                            if (fi.Length <= 0 || fi.Length > 20 * 1024 * 1024) continue;
                            Image img = DecodificarImagem(File.ReadAllBytes(caminho));
                            if (img != null) return img;
                        }
                        catch { }
                    }
                }
            }
            catch { }
            return null;
        }

        // ---------- relogio / estado ----------
        void Tic()
        {
            string assinaturaAntes = AssinaturaCena();
            bool visivel = Visible && WindowState != FormWindowState.Minimized;
            DateTime agora = DateTime.Now;
            double decorrido = (agora - ultimoTic).TotalSeconds;
            ultimoTic = agora;
            if (decorrido > 2) decorrido = 0.25;
            // Brilho na logo: varredura suave de ~1,6s a cada ~6s, so
            // com a janela visivel. Fora da varredura, nao repinta nada.
            // A fase e continua (0..1) e o desenho aplica ease-in-out
            // na posicao + alpha em curva senoidal: entrada e saida
            // graduais, sem borda dura do feixe.
            if (!visivel) { brilhoFase = -1; proximoBrilho = agora.AddSeconds(2); }
            else if (brilhoFase < 0 && agora >= proximoBrilho)
            {
                brilhoFase = 0; inicioBrilho = agora;
            }
            else if (brilhoFase >= 0)
            {
                brilhoFase = (agora - inicioBrilho).TotalMilliseconds / 1600.0;
                if (brilhoFase > 1) { brilhoFase = -1; proximoBrilho = agora.AddSeconds(6); }
            }
            if (visivel && tocando) eqFase += decorrido * 2.9;
            // Relogio da animacao do status da radio: so anda com a
            // janela visivel e na tela da radio animando (conectando,
            // reconectando ou pulso do AO VIVO). Minimizado: parado,
            // zero repintura.
            if (visivel && !modoLocal && estadoRadio != 0) statusFase += decorrido;

            // Pulo de faixa com problema chegou a hora: vale para
            // qualquer motor (inclusive sem WMPlayer no PC, quando so
            // os motores reserva existem) e mesmo minimizado.
            if (puloAgendado && !querTocarRadio && agora >= pularFaixaEm)
            {
                int proxPuloGeral = indicePuloAgendado;
                puloAgendado = false;
                TocarLocalInterno(proxPuloGeral);
                goto RepintarAposTic;
            }

            // Faixa local tocando num motor reserva (DirectShow/MCI):
            // vigia posicao/fim/falha dele e pula a vigia do WMPlayer.
            // Vale mesmo olhando a tela da radio (sem a radio tocando):
            // a sequencia de musicas nao pode travar por troca de tela.
            if (motorLocalAtual != 0 && !querTocarRadio)
            {
                ProcessarMotorReserva(agora);
                goto RepintarAposTic;
            }

            if (tocador != null)
            {
                try
                {
                    int estado = (int)tocador.playState; // 3 tocando, 2 pausado, 6 buffer, 8 fim, 10 pronto
                    bool estava = tocando;
                    tocando = estado == 3;
                    if (modoLocal)
                    {
                        // Pulo de faixa com problema chegou a hora: toca a
                        // proxima mesmo minimizado (o timer de 1s vigia;
                        // Invalidate com a janela minimizada nao repinta).
                        if (puloAgendado && agora >= pularFaixaEm)
                        {
                            int proxPulo = indicePuloAgendado;
                            puloAgendado = false;
                            TocarLocalInterno(proxPulo);
                            relogio.Interval = visivel ? 250 : 1000;
                            return;
                        }
                        // A midia carregada e mesmo a faixa pedida? Erro/fim
                        // de uma midia anterior (radio, faixa passada) nao
                        // pode matar o play novo nem virar mensagem errada.
                        bool midiaAtual = false;
                        try
                        {
                            string fonte = (string)tocador.currentMedia.sourceURL;
                            string fonteNorm = NormalizarCaminhoMidia(fonte);
                            string atualNorm = NormalizarCaminhoMidia(arquivoLocalAtual);
                            midiaAtual = fonteNorm.Length > 0 && atualNorm.Length > 0
                                && fonteNorm.Equals(atualNorm, StringComparison.OrdinalIgnoreCase);
                        }
                        catch { }
                        if (midiaAtual)
                        {
                            try
                            {
                                double d = (double)tocador.currentMedia.duration;
                                if (d > 0) duracaoLocal = d;
                                if (!arrastandoProgresso) posicaoLocal = (double)tocador.controls.currentPosition;
                            }
                            catch { }
                            if (estado == 3 && !arrastandoProgresso && posicaoLocal > maiorPosicaoLocal)
                                maiorPosicaoLocal = posicaoLocal;
                        }
                        if (estado == 3 && midiaAtual)
                        {
                            erroLocalPendente = null; // tocou: erro cedo era transitorio
                            faixaLocalTocou = true;
                            ultimaVezTocandoLocal = agora;
                            // Tocou de verdade: zera a trava anti-loop.
                            if (posicaoLocal >= 2 || (duracaoLocal > 0 && maiorPosicaoLocal >= duracaoLocal - 1))
                                falhasLocaisSeguidas = 0;
                            if (querTocarLocal)
                            {
                                status = "Tocando suas músicas"; // so diz tocando quando toca
                                retomouPlayLocal = false;
                            }
                        }
                        // erro do player (codec, arquivo corrompido)
                        string erroPlayer = null;
                        try
                        {
                            if ((int)tocador.error.errorCount > 0)
                            {
                                erroPlayer = (string)tocador.error.item(0).errorDescription;
                                tocador.error.clearErrorQueue();
                            }
                        }
                        catch { }
                        double desdePedido = (agora - inicioFaixaLocal).TotalSeconds;
                        double desdeTentativa = inicioTentativaLocal == DateTime.MinValue
                            ? desdePedido : (agora - inicioTentativaLocal).TotalSeconds;
                        // Erro so e da faixa atual se a midia carregada for
                        // comprovadamente ela (caminho completo). Erro de
                        // midia anterior/radio e descartado, nunca pula a
                        // faixa recem-clicada. Erro que chega com o player
                        // ainda abrindo/bufferizando fica pendente: so
                        // vira falha apos 2,5s de graca (6s se continuar
                        // em transicao) e se ela nao comecar a tocar.
                        if (erroPlayer != null && querTocarLocal && midiaAtual && estado != 3)
                        {
                            erroLocalPendente = erroPlayer;
                            erroLocalPendenteEm = agora;
                        }
                        bool playerAbrindo = estado == 6 || estado == 7 || estado == 9 || estado == 11;
                        double desdeErro = erroLocalPendenteEm == DateTime.MinValue
                            ? 999 : (agora - erroLocalPendenteEm).TotalSeconds;
                        bool erroAcionavel = erroLocalPendente != null && querTocarLocal && midiaAtual
                            && estado != 3 && desdeTentativa > 2.5 && desdeErro > 1.5
                            && (!playerAbrindo || desdeErro > 6);
                        double semTocar = ultimaVezTocandoLocal == DateTime.MinValue
                            ? desdePedido : (agora - ultimaVezTocandoLocal).TotalSeconds;
                        string nomeFaixa = indiceLocal >= 0 && indiceLocal < musicas.Count
                            ? Path.GetFileName(musicas[indiceLocal]) : "";
                        // Fim natural, de qualquer jeito que o WMPlayer
                        // avise: MediaEnded (8), Stopped (1) ou Ready (10)
                        // perto do fim (a posicao pode ja ter zerado, por
                        // isso a maior posicao alcancada), posicao colada
                        // no fim ainda tocando (seek ate o fim), ou faixa
                        // sem duracao conhecida que simplesmente acabou.
                        bool pertoDoFim = duracaoLocal > 0
                            && (maiorPosicaoLocal >= duracaoLocal - 2.5
                                || posicaoLocal >= duracaoLocal - 2.5);
                        bool tocouBastante = duracaoLocal <= 0
                            || maiorPosicaoLocal >= Math.Min(30, duracaoLocal * 0.5);
                        bool fimNatural = querTocarLocal && midiaAtual && faixaLocalTocou
                            && ((estado == 8 && (pertoDoFim || tocouBastante))
                                || ((estado == 1 || estado == 10)
                                    && (pertoDoFim || (duracaoLocal <= 0 && semTocar > 1.5)))
                                || (estado == 3 && duracaoLocal > 0
                                    && posicaoLocal >= duracaoLocal - 0.35 && desdePedido > 1));
                        if (fimNatural)
                        {
                            // Apertou uma, toca todas: proxima sozinha,
                            // respeitando aleatorio/repetir.
                            AvancarAutomatico();
                        }
                        else if (erroAcionavel)
                        {
                            FalhaFaixaLocal("Não consegui tocar \"" + nomeFaixa
                                + "\" neste PC (sem codec para o formato ou arquivo com problema).");
                        }
                        else if (estado == 8 && querTocarLocal && midiaAtual && !faixaLocalTocou)
                        {
                            // Acabou logo no comeco, longe do fim: guarda
                            // como falha pendente (graca de abertura) e
                            // retenta a mesma faixa antes de pular.
                            if (erroLocalPendente == null) { erroLocalPendente = "fim-precoce"; erroLocalPendenteEm = agora; }
                            if (desdeTentativa > 2.5)
                                FalhaFaixaLocal("Não consegui tocar \"" + nomeFaixa
                                    + "\" neste PC (sem codec para o formato ou arquivo com problema).");
                        }
                        else if (querTocarLocal && faixaLocalTocou && estado == 2 && semTocar > 1)
                        {
                            // Pausou por fora (tecla de midia do teclado):
                            // respeita a pausa, nao fica forcando play.
                            querTocarLocal = false;
                            status = "Pausado";
                        }
                        else if (querTocarLocal && faixaLocalTocou
                            && (estado == 1 || estado == 10) && semTocar > 3)
                        {
                            FalhaFaixaLocal("\"" + nomeFaixa + "\" parou antes do fim neste PC.");
                        }
                        // Pediu play e ainda nao esta tocando: insistir a
                        // cada ~0,8s (o play logo apos trocar a midia pode
                        // ser ignorado enquanto o player abre o arquivo).
                        // O prazo de 12s so vale para quem NUNCA tocou;
                        // buffer no meio da faixa nao vira erro.
                        else if (querTocarLocal && estado != 3)
                        {
                            double limiteAbertura = tentativasAberturaLocal == 0 ? 12 : 8;
                            if ((!faixaLocalTocou && desdeTentativa > limiteAbertura)
                                || (faixaLocalTocou && semTocar > 20))
                            {
                                FalhaFaixaLocal("Não consegui tocar \"" + nomeFaixa
                                    + "\" neste PC (sem codec para o formato ou arquivo com problema).");
                            }
                            else if (!playerAbrindo
                                && !(faixaLocalTocou && (estado == 1 || estado == 2 || estado == 10))
                                && (agora - ultimaRetentativaPlay).TotalSeconds > 0.8)
                            {
                                ultimaRetentativaPlay = agora;
                                retomouPlayLocal = true;
                                try { tocador.controls.play(); } catch { }
                            }
                        }
                    }
                    else if (querTocarRadio)
                    {
                        // Verde (estadoRadio 2) so com o stream tocando de
                        // verdade (playState 3). Buffer/espera = conectando
                        // animado; queda = reconectando animado, sem verde.
                        if (estado == 3)
                        {
                            estadoRadio = 2;
                            status = "AO VIVO — tocando agora";
                            falhasSeguidas = 0;
                        }
                        else if (estado == 2 && estadoRadio == 2)
                        {
                            // Pausou por fora (tecla de midia): respeita e
                            // volta ao neutro, sem verde de "conectado".
                            querTocarRadio = false; estadoRadio = 0;
                            tempoEscuta += DateTime.Now - inicioEscuta;
                            status = "Pausado";
                        }
                        else if (estado == 6 || estado == 9 || estado == 7 || estado == 11)
                        {
                            if ((agora - ultimaTentativa).TotalSeconds > 15)
                            {
                                // Buffer eterno: trata como queda e tenta
                                // de novo, em vez de "conectando" para sempre.
                                falhasSeguidas++;
                                TocarRadio();
                                estadoRadio = 3;
                                status = "A conexão caiu. Reconectando...";
                            }
                            else if (estadoRadio != 3)
                            {
                                estadoRadio = 1;
                                status = "Conectando à rádio...";
                            }
                        }
                        else if ((DateTime.Now - ultimaTentativa).TotalSeconds > 12)
                        {
                            falhasSeguidas++;
                            TocarRadio();
                            estadoRadio = 3;
                            status = "A conexão caiu. Reconectando...";
                        }
                        else if (estadoRadio == 2)
                        {
                            // Saiu do tocando sem ser buffer conhecido:
                            // nao mantem o verde aceso sem som.
                            estadoRadio = 1;
                            status = "Conectando à rádio...";
                        }
                    }
                    if (estava != tocando) { }
                }
                catch { }
            }
            RepintarAposTic:
            // Timer adaptativo: varredura do brilho pede quadros rapidos
            // por <1s; animacao do status da radio (conectando/AO VIVO)
            // pede 80-125ms SO enquanto anima e a janela esta visivel,
            // repintando regioezinhas; tocando local, 250ms bastam;
            // parado/pausado/minimizado, 1s so para vigiar o player
            // (fim de faixa, reconexao) sem repintar nada.
            bool animandoStatus = visivel && !modoLocal && estadoRadio != 0;
            int intervalo = !visivel ? 1000
                : brilhoFase >= 0 ? 33
                : animandoStatus ? (estadoRadio == 2 ? 125 : 80)
                : (tocando || querTocarRadio || querTocarLocal || puloAgendado || procurandoMusicas) ? 250
                : 1000;
            if (relogio.Interval != intervalo) relogio.Interval = intervalo;
            if (!visivel) return;
            CalcularLayout();
            if (AssinaturaCena() != assinaturaAntes) { Invalidate(); return; }
            // Nada da cena estatica mudou: repintar SO as regioes vivas.
            if (brilhoFase >= 0)
            {
                Invalidate(rLogo);
                Invalidate(rLogoApp);
                // Mesmo sweep na thumb grande, so enquanto toca (economia:
                // pausado/parado nao repinta a capa).
                if (tocando) Invalidate(rCapaCache);
            }
            if (!modoLocal)
            {
                if (animandoStatus)
                {
                    // So o cabecalho, a linha de status e o equalizador:
                    // tres regioezinhas por cima do cache da cena.
                    Invalidate(rCabecalhoRadio);
                    Invalidate(rStatusRadio);
                    Invalidate(rEq);
                }
                if (tocando) { Invalidate(rGuiaRadio); Invalidate(rProgresso); }
            }
            else if (tocando || arrastandoProgresso) Invalidate(rProgresso);
        }

        // ---------- desenho ----------
        static GraphicsPath Arredondado(Rectangle r, int raio)
        {
            GraphicsPath p = new GraphicsPath();
            int d = raio * 2;
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        int ItensVisiveisLista()
        {
            int n = rLista.Height / AlturaItemLista;
            return n < 1 ? 1 : n;
        }

        void LimitarRolagemLista()
        {
            int maximo = musicas.Count - ItensVisiveisLista();
            if (maximo < 0) maximo = 0;
            if (rolagemLista > maximo) rolagemLista = maximo;
            if (rolagemLista < 0) rolagemLista = 0;
        }

        void GarantirItemVisivel(int indice)
        {
            if (indice < 0) return;
            if (indice < rolagemLista) rolagemLista = indice;
            else if (indice >= rolagemLista + ItensVisiveisLista())
                rolagemLista = indice - ItensVisiveisLista() + 1;
            LimitarRolagemLista();
        }

        // Lista inteira desenhada aqui: fundo, itens visiveis, destaque e
        // barra de rolagem. Sem ListBox (que mostrava so 1 item de 1265).
        void DesenharLista(Graphics g)
        {
            LimitarRolagemLista();
            using (GraphicsPath p = Arredondado(rLista, 12))
            using (SolidBrush b = new SolidBrush(Color.FromArgb(24, 18, 48)))
                g.FillPath(b, p);
            if (musicas.Count == 0)
            {
                using (Font f = new Font("Segoe UI", 10.5f))
                using (SolidBrush b = new SolidBrush(Color.FromArgb(200, 190, 235)))
                    g.DrawString(procurandoMusicas ? "Procurando músicas..." : "Nenhuma música aqui ainda. Clique em Escolher pasta.",
                        f, b, rLista.X + 16, rLista.Y + 14);
                rRolagem = Rectangle.Empty; rPolegarRolagem = Rectangle.Empty;
                return;
            }
            int visiveis = ItensVisiveisLista();
            bool temBarra = musicas.Count > visiveis;
            int larguraTexto = rLista.Width - 44 - (temBarra ? 16 : 0);
            GraphicsState estado = g.Save();
            using (GraphicsPath p = Arredondado(rLista, 12)) g.SetClip(p);
            using (Font f = new Font("Segoe UI", 10.5f))
            {
                StringFormat sf = new StringFormat();
                sf.Trimming = StringTrimming.EllipsisCharacter;
                sf.FormatFlags = StringFormatFlags.NoWrap;
                sf.LineAlignment = StringAlignment.Center;
                for (int v = 0; v < visiveis; v++)
                {
                    int indice = rolagemLista + v;
                    if (indice >= musicas.Count) break;
                    Rectangle item = new Rectangle(rLista.X, rLista.Y + v * AlturaItemLista,
                        rLista.Width, AlturaItemLista);
                    bool sel = indice == indiceSelecionado;
                    bool atual = indice == indiceLocal;
                    if (sel || atual)
                        using (SolidBrush b = new SolidBrush(Color.FromArgb(88, 40, 160)))
                            g.FillRectangle(b, item);
                    if (atual) DesenharNota(g, new Rectangle(item.X + 8, item.Y + 5, 18, 20),
                        Color.FromArgb(255, 120, 225));
                    using (SolidBrush b = new SolidBrush(atual ? Color.FromArgb(255, 170, 230) : Color.White))
                        g.DrawString(Path.GetFileNameWithoutExtension(musicas[indice]), f, b,
                            new Rectangle(item.X + 32, item.Y, larguraTexto, item.Height), sf);
                }
            }
            g.Restore(estado);
            // barra de rolagem
            if (temBarra)
            {
                rRolagem = new Rectangle(rLista.Right - 14, rLista.Y + 6, 8, rLista.Height - 12);
                using (GraphicsPath p = Arredondado(rRolagem, 4))
                using (SolidBrush b = new SolidBrush(Color.FromArgb(60, 255, 255, 255)))
                    g.FillPath(b, p);
                int alturaPolegar = Math.Max(36, rRolagem.Height * visiveis / musicas.Count);
                int maximo = musicas.Count - visiveis;
                int yPolegar = rRolagem.Y + (maximo > 0
                    ? (rRolagem.Height - alturaPolegar) * rolagemLista / maximo : 0);
                rPolegarRolagem = new Rectangle(rRolagem.X, yPolegar, rRolagem.Width, alturaPolegar);
                using (GraphicsPath p = Arredondado(rPolegarRolagem, 4))
                using (LinearGradientBrush b = new LinearGradientBrush(rPolegarRolagem,
                    Color.FromArgb(190, 90, 255), Color.FromArgb(255, 80, 220), 90f))
                    g.FillPath(b, p);
            }
            else { rRolagem = Rectangle.Empty; rPolegarRolagem = Rectangle.Empty; }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            // A pintura NUNCA pode propagar excecao: no WinForms isso
            // vira a janela branca com X vermelho. Se algo falhar,
            // desenha o basico (fundo escuro + cache se existir) e o
            // programa continua utilizavel.
            Graphics g = e.Graphics;
            try
            {
                CalcularLayout();
                GarantirCache();
                // Blit 1:1 so da regiao invalidada, sem reescalar nada.
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                Rectangle clip = e.ClipRectangle;
                if (clip.Width > 0 && clip.Height > 0 && cacheCena != null)
                    g.DrawImage(cacheCena, clip, clip, GraphicsUnit.Pixel);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.Bilinear;
                DesenharDinamico(g, clip);
            }
            catch
            {
                try
                {
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(24, 16, 40)))
                        g.FillRectangle(b, e.ClipRectangle);
                    if (cacheCena != null)
                        g.DrawImage(cacheCena, e.ClipRectangle, e.ClipRectangle, GraphicsUnit.Pixel);
                }
                catch { }
            }
        }

        // Silhueta da logo (pixels nao transparentes), montada uma
        // unica vez em grade grossa: o brilho fica so dentro do
        // desenho da logo, sem vazar para o fundo nos cantos.
        GraphicsPath MontarRecorteLogo(Image imagem, Rectangle area)
        {
            try
            {
                Bitmap bmp = imagem as Bitmap;
                if (bmp == null) return null;
                GraphicsPath caminho = new GraphicsPath();
                int passo = 4;
                float sx = (float)area.Width / bmp.Width;
                float sy = (float)area.Height / bmp.Height;
                for (int y = 0; y < bmp.Height; y += passo)
                    for (int x = 0; x < bmp.Width; x += passo)
                        if (bmp.GetPixel(x, y).A > 40)
                            caminho.AddRectangle(new RectangleF(
                                area.X + x * sx, area.Y + y * sy,
                                passo * sx + 0.6f, passo * sy + 0.6f));
                return caminho;
            }
            catch { return null; }
        }

        void GarantirRecorteLogo()
        {
            if (recorteLogo == null && logo != null)
                recorteLogo = MontarRecorteLogo(logo, rLogo);
        }

        void GarantirRecorteLogoApp()
        {
            if (recorteLogoApp == null && logoApp != null)
                recorteLogoApp = MontarRecorteLogo(logoApp, rLogoApp);
        }

        // Transicao suave de brilho numa logo: posicao com ease-in-out
        // (devagar nas pontas, continua no meio), intensidade em curva
        // senoidal (nasce e morre sem corte) e feixe largo com gradiente
        // de varias paradas (sem borda visivel), recortado pela silhueta
        // da logo. A fase e a mesma para logo Roby, logo App By e thumb:
        // uma varredura so, todas juntas.
        void DesenharBrilhoLogo(Graphics g, Rectangle area,
            GraphicsPath recorte, int larguraFeixe)
        {
            double t = Math.Max(0, Math.Min(1, brilhoFase));
            double ease = 0.5 - 0.5 * Math.Cos(Math.PI * t);
            double envelope = Math.Sin(Math.PI * t);
            int alfaMax = (int)(86 * envelope);
            if (alfaMax <= 0) return;
            GraphicsState estado = g.Save();
            if (recorte != null) g.SetClip(recorte);
            else g.SetClip(area);
            float x = (float)(area.X - larguraFeixe
                + (area.Width + 2 * larguraFeixe) * ease);
            RectangleF feixe = new RectangleF(x, area.Y - 14,
                larguraFeixe, area.Height + 28);
            using (LinearGradientBrush b = new LinearGradientBrush(
                feixe, Color.Transparent, Color.Transparent, 18f))
            {
                ColorBlend mistura = new ColorBlend(5);
                mistura.Positions = new float[] { 0f, 0.28f, 0.5f, 0.72f, 1f };
                mistura.Colors = new Color[]
                {
                    Color.FromArgb(0, 255, 255, 255),
                    Color.FromArgb((int)(alfaMax * 0.32), 255, 255, 255),
                    Color.FromArgb(alfaMax, 255, 255, 255),
                    Color.FromArgb((int)(alfaMax * 0.32), 255, 255, 255),
                    Color.FromArgb(0, 255, 255, 255)
                };
                b.InterpolationColors = mistura;
                g.FillRectangle(b, feixe);
            }
            g.Restore(estado);
        }

        // Pedacinhos que mudam com o tempo, desenhados por cima do cache
        // somente quando a regiao deles foi invalidada.
        void DesenharDinamico(Graphics g, Rectangle clip)
        {
            // Brilho das logos isolado: erro aqui nao quebra a janela.
            // Logo Roby DJ Mix e logo App By Lubertomzk na mesma
            // varredura/fase do brilho da thumb.
            try
            {
                if (brilhoFase >= 0 && logo != null && clip.IntersectsWith(rLogo))
                {
                    GarantirRecorteLogo();
                    DesenharBrilhoLogo(g, rLogo, recorteLogo, 72);
                }
                if (brilhoFase >= 0 && logoApp != null && clip.IntersectsWith(rLogoApp))
                {
                    GarantirRecorteLogoApp();
                    DesenharBrilhoLogo(g, rLogoApp, recorteLogoApp, 76);
                }
            }
            catch { }
            // Mesmo brilho suave da logo sobre a thumb grande (capa da
            // musica local ou foto da radio), sincronizado no mesmo
            // sweep/timer, recortado nos cantos arredondados da thumb e
            // mais discreto para nao estragar a capa. So enquanto toca.
            // Brilho da thumb isolado idem.
            try
            {
            if (brilhoFase >= 0 && tocando && clip.IntersectsWith(rCapaCache))
            {
                double t = Math.Max(0, Math.Min(1, brilhoFase));
                double ease = 0.5 - 0.5 * Math.Cos(Math.PI * t);
                int alfaMax = (int)(52 * Math.Sin(Math.PI * t));
                if (alfaMax > 0)
                {
                    GraphicsState estado = g.Save();
                    using (GraphicsPath p = Arredondado(rCapaCache, 22)) g.SetClip(p);
                    int larguraFeixe = 150;
                    float x = (float)(rCapaCache.X - larguraFeixe
                        + (rCapaCache.Width + 2 * larguraFeixe) * ease);
                    RectangleF feixe = new RectangleF(x, rCapaCache.Y - 20,
                        larguraFeixe, rCapaCache.Height + 40);
                    using (LinearGradientBrush b = new LinearGradientBrush(
                        feixe, Color.Transparent, Color.Transparent, 18f))
                    {
                        ColorBlend mistura = new ColorBlend(5);
                        mistura.Positions = new float[] { 0f, 0.28f, 0.5f, 0.72f, 1f };
                        mistura.Colors = new Color[]
                        {
                            Color.FromArgb(0, 255, 255, 255),
                            Color.FromArgb((int)(alfaMax * 0.32), 255, 255, 255),
                            Color.FromArgb(alfaMax, 255, 255, 255),
                            Color.FromArgb((int)(alfaMax * 0.32), 255, 255, 255),
                            Color.FromArgb(0, 255, 255, 255)
                        };
                        b.InterpolationColors = mistura;
                        g.FillRectangle(b, feixe);
                    }
                    g.Restore(estado);
                }
            }
            }
            catch { }
            // Guia/selo ON AIR, status, progresso e volume isolados:
            // qualquer erro neles desenha o resto normalmente.
            try
            {
                if (!modoLocal && clip.IntersectsWith(rGuiaRadio))
                    DesenharGuia(g, rGuiaRadio, 0, "Rádio", "ao vivo", true);
            }
            catch { }
            // Equalizador isolado idem.
            try
            {
            if (!modoLocal && clip.IntersectsWith(rEq))
            {
                int ix = ixConteudo;
                // Equalizador acompanha o estado: verde ao vivo, roxo
                // ondulando no conectando, baixinho e neutro parado.
                Color corEq = estadoRadio == 2 ? Color.FromArgb(70, 255, 150)
                    : estadoRadio == 3 ? Color.FromArgb(255, 190, 90)
                    : estadoRadio == 1 ? Color.FromArgb(190, 120, 255)
                    : Color.FromArgb(150, 140, 190);
                for (int i = 0; i < 4; i++)
                {
                    double alt = estadoRadio == 2
                        ? 8 + 7 * Math.Abs(Math.Sin(eqFase + i * 1.1))
                        : estadoRadio != 0
                            ? 5 + 6 * Math.Abs(Math.Sin(statusFase * 4.2 + i * 1.1))
                            : 4;
                    using (SolidBrush b = new SolidBrush(corEq))
                        g.FillRectangle(b, ix + i * 7, cartaoCache.Y + 44 - (float)alt, 4, (float)alt);
                }
            }
            }
            catch { }
            try
            {
                if (!modoLocal && (clip.IntersectsWith(rCabecalhoRadio) || clip.IntersectsWith(rStatusRadio)))
                    DesenharStatusRadio(g);
            }
            catch { }
            try { if (clip.IntersectsWith(rProgresso)) DesenharProgresso(g); } catch { }
            try
            {
                Rectangle rVolCaixa = new Rectangle(cartaoCache.X + 40, cartaoCache.Bottom - 44, cartaoCache.Width - 80, 34);
                if (clip.IntersectsWith(rVolCaixa)) DesenharVolume(g, rVolCaixa);
            }
            catch { }
        }

        // Pontinho "live" com halo pulsante suave (alpha/raio em seno,
        // sem piscar duro). Animado=false: pontinho neutro parado.
        void DesenharPontoLive(Graphics g, float cx, float cy, Color cor, double pulso, bool animado)
        {
            if (animado)
            {
                float raioHalo = (float)(7 + 3.5 * pulso);
                using (SolidBrush b = new SolidBrush(Color.FromArgb(
                    (int)(36 + 54 * pulso), cor.R, cor.G, cor.B)))
                    g.FillEllipse(b, cx - raioHalo, cy - raioHalo, raioHalo * 2, raioHalo * 2);
            }
            using (SolidBrush b = new SolidBrush(cor))
                g.FillEllipse(b, cx - 4, cy - 4, 8, 8);
            using (SolidBrush b = new SolidBrush(Color.FromArgb(220, 255, 255, 255)))
                g.FillEllipse(b, cx - 1.6f, cy - 1.6f, 3.2f, 3.2f);
        }

        // Cabecalho + linha de status da radio, desenhados por cima do
        // cache so nas regioezinhas deles:
        // - conectando/reconectando: texto com pontinhos animados e
        //   pulso roxo (ou ambar na reconexao), equalizador ondulando;
        // - AO VIVO (tocando de verdade): verde vivo com pontinho
        //   pulsante, titulo em gradiente verde na cena estatica e a
        //   musica/artista vindos dos metadados da Zeno;
        // - parado/pausado/erro: neutro, sem verde de "conectado".
        void DesenharStatusRadio(Graphics g)
        {
            int ix = ixConteudo;
            int yCab = cartaoCache.Y + 28;
            int yStatus = cartaoCache.Y + 222;
            double pulso = 0.5 + 0.5 * Math.Sin(statusFase * 3.6);
            string pontinhos = new string('.', (int)(statusFase * 2.2) % 4);
            if (estadoRadio == 2)
            {
                Color verde = Color.FromArgb(80, 255, 160);
                DesenharPontoLive(g, ix + 42, yCab + 7, verde, pulso, true);
                using (SolidBrush b = new SolidBrush(Color.FromArgb(140, 255, 190)))
                    g.DrawString("TOCANDO AGORA • AO VIVO", fonteCabecalhoRadio, b, ix + 56, yCab);
                DesenharPontoLive(g, ix + 7, yStatus + 8, verde, pulso, true);
                using (SolidBrush b = new SolidBrush(verde))
                    g.DrawString("AO VIVO — tocando agora", fonteStatusRadio, b, ix + 20, yStatus);
            }
            else if (estadoRadio == 1 || estadoRadio == 3)
            {
                bool reconectando = estadoRadio == 3;
                Color cor = reconectando
                    ? Color.FromArgb(255, 190, 90) : Color.FromArgb(200, 150, 255);
                int alfa = (int)(185 + 70 * pulso);
                DesenharPontoLive(g, ix + 42, yCab + 7, cor, pulso, true);
                using (SolidBrush b = new SolidBrush(Color.FromArgb(alfa, cor.R, cor.G, cor.B)))
                    g.DrawString((reconectando ? "RECONECTANDO" : "CONECTANDO À RÁDIO") + pontinhos,
                        fonteCabecalhoRadio, b, ix + 56, yCab);
                DesenharPontoLive(g, ix + 7, yStatus + 8, cor, pulso, true);
                // TrimEnd(char) nao existe no .NET Framework (so no
                // Mono/.NET novo): usar a sobrecarga TrimEnd(char[]).
                string baseStatus = (status ?? "").TrimEnd(new char[] { '.' });
                using (SolidBrush b = new SolidBrush(Color.FromArgb(alfa, 225, 215, 255)))
                {
                    StringFormat sf = new StringFormat();
                    sf.Trimming = StringTrimming.EllipsisCharacter;
                    sf.FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.LineLimit;
                    g.DrawString(baseStatus + pontinhos, fonteStatusRadio, b,
                        new Rectangle(ix + 20, yStatus, iwConteudo - 20, 22), sf);
                }
            }
            else
            {
                DesenharPontoLive(g, ix + 42, yCab + 7,
                    Color.FromArgb(150, 140, 190), 0, false);
                using (SolidBrush b = new SolidBrush(Color.FromArgb(205, 195, 240)))
                    g.DrawString("RÁDIO AO VIVO", fonteCabecalhoRadio, b, ix + 56, yCab);
                using (SolidBrush b = new SolidBrush(Color.FromArgb(190, 180, 225)))
                {
                    StringFormat sf = new StringFormat();
                    sf.Trimming = StringTrimming.EllipsisCharacter;
                    sf.FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.LineLimit;
                    g.DrawString(status ?? "", fonteStatusRadio, b,
                        new Rectangle(ix, yStatus, iwConteudo, 22), sf);
                }
            }
        }

        void DesenharProgresso(Graphics g)
        {
            // barra de progresso / ao vivo
            int py = cartaoCache.Bottom - 158;
            rProgresso = new Rectangle(cartaoCache.X + 40, py, cartaoCache.Width - 80, 44);
            double fracao;
            string tempoEsq, tempoDir;
            if (modoLocal)
            {
                fracao = duracaoLocal > 0 ? Math.Min(1, posicaoLocal / duracaoLocal) : 0;
                tempoEsq = FormatarTempo(posicaoLocal);
                tempoDir = "-" + FormatarTempo(Math.Max(0, duracaoLocal - posicaoLocal)) + " / " + FormatarTempo(duracaoLocal);
            }
            else
            {
                TimeSpan t = tempoEscuta + (tocando ? DateTime.Now - inicioEscuta : TimeSpan.Zero);
                fracao = tocando ? (t.TotalSeconds % 60) / 60.0 : 0;
                tempoEsq = FormatarTempo(t.TotalSeconds);
                tempoDir = "AO VIVO";
            }
            Rectangle trilho = new Rectangle(rProgresso.X, py + 8, rProgresso.Width, 6);
            using (GraphicsPath p = Arredondado(trilho, 3))
            using (SolidBrush b = new SolidBrush(Color.FromArgb(90, 255, 255, 255)))
                g.FillPath(b, p);
            int larguraCheia = (int)(trilho.Width * fracao);
            if (larguraCheia > 6)
            {
                Rectangle cheia = new Rectangle(trilho.X, trilho.Y, larguraCheia, 6);
                using (GraphicsPath p = Arredondado(cheia, 3))
                using (LinearGradientBrush b = new LinearGradientBrush(cheia,
                    Color.FromArgb(80, 180, 255), Color.FromArgb(255, 80, 220), 0f))
                    g.FillPath(b, p);
            }
            using (SolidBrush b = new SolidBrush(Color.White))
                g.FillEllipse(b, trilho.X + larguraCheia - 8, py + 3, 16, 16);
            using (Font f = new Font("Segoe UI", 9.5f))
            {
                using (SolidBrush b = new SolidBrush(Color.FromArgb(210, 200, 240)))
                    g.DrawString(tempoEsq, f, b, trilho.X, py + 20);
                // "AO VIVO" da barra tambem verde quando conectado.
                Color corDir = !modoLocal && estadoRadio == 2
                    ? Color.FromArgb(80, 255, 160) : Color.FromArgb(210, 200, 240);
                using (SolidBrush b = new SolidBrush(corDir))
                {
                    SizeF tam = g.MeasureString(tempoDir, f);
                    g.DrawString(tempoDir, f, b, trilho.Right - tam.Width, py + 20);
                }
            }

        }

        void DesenharVolume(Graphics g, Rectangle rVolCaixa)
        {
            // volume
            // rVolCaixa vem do layout
            using (GraphicsPath p = Arredondado(rVolCaixa, 17))
            using (SolidBrush b = new SolidBrush(Color.FromArgb(40, 255, 255, 255)))
                g.FillPath(b, p);
            DesenharAltoFalante(g, new Rectangle(rVolCaixa.X + 14, rVolCaixa.Y + 7, 24, 20), volume == 0);
            rVolume = new Rectangle(rVolCaixa.X + 52, rVolCaixa.Y + 6, rVolCaixa.Width - 164, 22);
            Rectangle vTrilho = new Rectangle(rVolume.X, rVolume.Y + 8, rVolume.Width, 6);
            using (GraphicsPath p = Arredondado(vTrilho, 3))
            using (SolidBrush b = new SolidBrush(Color.FromArgb(90, 255, 255, 255)))
                g.FillPath(b, p);
            int vCheia = (int)(vTrilho.Width * volume / 100.0);
            if (vCheia > 6)
            {
                Rectangle cheia = new Rectangle(vTrilho.X, vTrilho.Y, vCheia, 6);
                using (GraphicsPath p = Arredondado(cheia, 3))
                using (LinearGradientBrush b = new LinearGradientBrush(cheia,
                    Color.FromArgb(80, 220, 255), Color.FromArgb(190, 90, 255), 0f))
                    g.FillPath(b, p);
            }
            using (SolidBrush b = new SolidBrush(Color.White))
                g.FillEllipse(b, vTrilho.X + vCheia - 8, rVolume.Y + 3, 16, 16);
            // texto medido e alinhado a direita DENTRO da caixa:
            // "Volume 100%" nunca vaza/corta, em nenhum valor
            using (Font f = new Font("Segoe UI", 10f))
            using (SolidBrush b = new SolidBrush(Color.FromArgb(220, 212, 250)))
            {
                string textoVolume = "Volume " + volume + "%";
                SizeF tam = g.MeasureString(textoVolume, f);
                g.DrawString(textoVolume, f, b,
                    rVolCaixa.Right - 14 - tam.Width, rVolCaixa.Y + 8);
            }
        }

        void DesenharCenaEstatica(Graphics g)
        {
            Rectangle tela = ClientRectangle;

            // fundo escuro neon com banner no topo
            using (LinearGradientBrush b = new LinearGradientBrush(tela,
                Color.FromArgb(16, 10, 38), Color.FromArgb(6, 4, 18), 60f))
                g.FillRectangle(b, tela);
            if (banner != null)
            {
                Rectangle rb = new Rectangle(0, 0, tela.Width, 150);
                g.DrawImage(banner, rb);
                using (LinearGradientBrush b = new LinearGradientBrush(rb,
                    Color.FromArgb(40, 10, 8, 24), Color.FromArgb(255, 10, 8, 24), 90f))
                    g.FillRectangle(b, rb);
            }
            // brilhos roxo/rosa
            using (SolidBrush b = new SolidBrush(Color.FromArgb(38, 150, 60, 255)))
                g.FillEllipse(b, tela.Width - 320, -160, 420, 420);
            using (SolidBrush b = new SolidBrush(Color.FromArgb(30, 255, 60, 180)))
                g.FillEllipse(b, 90, tela.Height - 240, 380, 380);

            // lateral esquerda (topo livre: rosto do banner a mostra)
            rLogo = new Rectangle(38, tela.Height - 196, 96, 77);
            rLogoApp = new Rectangle(36, tela.Height - 110, 100, 100);
            if (logo != null) g.DrawImage(logo, rLogo);
            rGuiaRadio = new Rectangle(14, 140, 140, 54);
            rGuiaLocal = new Rectangle(14, 202, 140, 54);
            DesenharGuia(g, rGuiaRadio, 0, "Rádio", "ao vivo", !modoLocal);
            DesenharGuia(g, rGuiaLocal, 1, "Minhas", "Músicas", modoLocal);

            // redes sociais na lateral: so os 3 icones desenhados
            // (Facebook, Instagram, SoundCloud), sem texto/lista.
            foreach (RedeSocial rede in redes)
                DesenharIconeRede(g, rede.Area, rede.Tipo);
            // fotinha clicavel (a pessoa escolhe a foto dela)
            // Perfil logo abaixo das redes, agrupado no topo da lateral.
            rFoto = new Rectangle(12, 338, 76, 76);
            rNome = new Rectangle(90, 338, 74, 76);
            {
                Image foto = fotoUsuario != null ? fotoUsuario : capaRadio;
                GraphicsState estadoFoto = g.Save();
                using (GraphicsPath p = new GraphicsPath())
                {
                    p.AddEllipse(rFoto);
                    g.SetClip(p);
                }
                if (foto != null)
                {
                    float escala = Math.Max((float)rFoto.Width / foto.Width, (float)rFoto.Height / foto.Height);
                    int w = (int)(foto.Width * escala), h = (int)(foto.Height * escala);
                    g.DrawImage(foto, rFoto.X + (rFoto.Width - w) / 2, rFoto.Y + (rFoto.Height - h) / 2, w, h);
                }
                g.Restore(estadoFoto);
                using (Pen pen = new Pen(Color.FromArgb(200, 220, 130, 255), 2f))
                    g.DrawEllipse(pen, rFoto);
                // selinho de camera indicando que da para trocar
                Rectangle selo = new Rectangle(rFoto.Right - 24, rFoto.Bottom - 24, 26, 26);
                using (SolidBrush b = new SolidBrush(Color.FromArgb(150, 60, 255)))
                    g.FillEllipse(b, selo);
                DesenharCamera(g, new Rectangle(selo.X + 5, selo.Y + 6, 16, 14));
            }
            if (nomeUsuario.Length > 0)
            {
                // nome/nick ao lado da fotinha, numa linha so (reticencias
                // se for longo); clicar nele troca so o nome
                using (Font f = new Font("Segoe UI", 8.5f, FontStyle.Bold))
                using (SolidBrush b = new SolidBrush(Color.White))
                {
                    StringFormat sf = new StringFormat();
                    sf.Trimming = StringTrimming.EllipsisCharacter;
                    sf.FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.LineLimit;
                    g.DrawString(nomeUsuario, f, b,
                        new Rectangle(92, rFoto.Y + 18, 70, 22), sf);
                }
                using (Font f = new Font("Segoe UI", 7.5f))
                using (SolidBrush b = new SolidBrush(Color.FromArgb(190, 180, 225)))
                    g.DrawString("clique p/ trocar", f, b, 92, rFoto.Y + 40);
            }
            else
            {
                using (Font f = new Font("Segoe UI", 9f, FontStyle.Bold))
                using (SolidBrush b = new SolidBrush(Color.White))
                    g.DrawString("Sua foto", f, b, 92, rFoto.Y + 18);
                using (Font f = new Font("Segoe UI", 7.5f))
                using (SolidBrush b = new SolidBrush(Color.FromArgb(190, 180, 225)))
                    g.DrawString("clique p/ trocar", f, b, 92, rFoto.Y + 40);
            }
            // Credito no rodape: somente a logo APP BY LUBERTOMZK,
            // centralizada na lateral, logo abaixo da logo Roby DJ Mix,
            // as duas menores e com respiro para o conjunto ficar leve.
            // Sem texto escrito ao lado.
            using (SolidBrush b = new SolidBrush(Color.FromArgb(28, 170, 70, 255)))
                g.FillEllipse(b, 28, tela.Height - 116, 116, 116);
            if (logoApp != null)
                g.DrawImage(logoApp, rLogoApp);

            // cartao de vidro
            Rectangle cartao = new Rectangle(172, 26, tela.Width - 198, tela.Height - 52);
            using (GraphicsPath p = Arredondado(cartao, 28))
            {
                using (SolidBrush b = new SolidBrush(Color.FromArgb(52, 255, 255, 255)))
                    g.FillPath(b, p);
                using (Pen pen = new Pen(Color.FromArgb(90, 200, 170, 255), 1.4f))
                    g.DrawPath(pen, p);
            }

            // capa grande a esquerda
            Rectangle rCapa = new Rectangle(cartao.X + 26, cartao.Y + 26, 330, 330);
            Image capa = modoLocal && capaLocal != null ? capaLocal : capaRadio;
            if (capa != null)
            {
                GraphicsState estado = g.Save();
                using (GraphicsPath p = Arredondado(rCapa, 22)) g.SetClip(p);
                // preencher sem deformar
                float escala = Math.Max((float)rCapa.Width / capa.Width, (float)rCapa.Height / capa.Height);
                int w = (int)(capa.Width * escala), h = (int)(capa.Height * escala);
                g.DrawImage(capa, rCapa.X + (rCapa.Width - w) / 2, rCapa.Y + (rCapa.Height - h) / 2, w, h);
                g.Restore(estado);
                using (GraphicsPath p = Arredondado(rCapa, 22))
                using (Pen pen = new Pen(Color.FromArgb(120, 220, 180, 255), 1.2f))
                    g.DrawPath(pen, p);
            }
            // logo pequena sobre a capa
            if (logo != null) g.DrawImage(logo, new Rectangle(rCapa.X + 10, rCapa.Bottom - 74, 84, 68));

            int ix = rCapa.Right + 30;
            int iw = cartao.Right - ix - 26;

            if (modoLocal)
            {
                // lista de musicas a direita
                using (Font f = new Font("Segoe UI", 15f, FontStyle.Bold))
                using (SolidBrush b = new SolidBrush(Color.White))
                    g.DrawString("Minhas Músicas", f, b, ix, cartao.Y + 22);
                rPasta = new Rectangle(ix, cartao.Y + 56, 230, 36);
                using (GraphicsPath p = Arredondado(rPasta, 18))
                {
                    using (LinearGradientBrush b = new LinearGradientBrush(rPasta,
                        Color.FromArgb(150, 60, 255), Color.FromArgb(255, 60, 180), 0f))
                        g.FillPath(b, p);
                }
                DesenharPasta(g, new Rectangle(rPasta.X + 18, rPasta.Y + 9, 24, 18));
                using (Font f = new Font("Segoe UI", 10.5f, FontStyle.Bold))
                using (SolidBrush b = new SolidBrush(Color.White))
                {
                    StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                    g.DrawString("Escolher pasta", f, b,
                        new Rectangle(rPasta.X + 34, rPasta.Y, rPasta.Width - 34, rPasta.Height), sf);
                }
                if (!string.IsNullOrEmpty(resumoPasta))
                {
                    using (Font f = new Font("Segoe UI", 9.5f))
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(215, 205, 245)))
                        DesenharTextoLimitado(g, resumoPasta, f, Color.FromArgb(215, 205, 245),
                            new Rectangle(ix + 242, cartao.Y + 56, iw - 242, 38), 2);
                }
                rLista = new Rectangle(ix, cartao.Y + 104, iw, 240);
                DesenharLista(g);
            }
            else
            {
                rLista = Rectangle.Empty; rRolagem = Rectangle.Empty; rPolegarRolagem = Rectangle.Empty;
                rPasta = Rectangle.Empty;
                // Cabecalho, equalizador e linha de status sao dinamicos
                // (DesenharDinamico): conectando animado, AO VIVO verde.
                // Titulo grande (musica da Zeno ou DJ ROBY MIX): gradiente
                // neon; ao vivo, puxando para o verde de "conectado".
                {
                    Rectangle areaTitulo = new Rectangle(ix, cartao.Y + 58, iw, 96);
                    using (Font f = new Font("Segoe UI", 25f, FontStyle.Bold))
                    using (LinearGradientBrush b = new LinearGradientBrush(areaTitulo,
                        estadoRadio == 2 ? Color.FromArgb(235, 255, 240) : Color.White,
                        estadoRadio == 2 ? Color.FromArgb(110, 255, 170) : Color.FromArgb(215, 190, 255), 0f))
                    {
                        StringFormat sf = new StringFormat();
                        sf.Trimming = StringTrimming.EllipsisCharacter;
                        sf.FormatFlags = StringFormatFlags.LineLimit;
                        g.DrawString(tituloRadio ?? "", f, b, areaTitulo, sf);
                    }
                }
                DesenharTextoLimitado(g, artistaRadio, new Font("Segoe UI", 14f),
                    Color.FromArgb(215, 205, 245), new Rectangle(ix, cartao.Y + 158, iw, 56), 2);
            }

            // titulo local acima dos controles
            if (modoLocal)
            {
                DesenharTextoLimitado(g, tituloLocal + "  —  " + artistaLocal, new Font("Segoe UI", 13.5f, FontStyle.Bold),
                    Color.White, new Rectangle(cartao.X + 26, rCapa.Bottom + 8, cartao.Width - 52, 30), 1);
                DesenharTextoLimitado(g, status, new Font("Segoe UI", 9.5f),
                    Color.FromArgb(200, 190, 235), new Rectangle(cartao.X + 26, rCapa.Bottom + 36, cartao.Width - 52, 20), 1);
            }

            // controles centrais
            int cy = cartao.Bottom - 96;
            int centro = cartao.X + cartao.Width / 2;
            rPlay = new Rectangle(centro - 36, cy - 36, 72, 72);
            rAnterior = new Rectangle(centro - 118, cy - 26, 52, 52);
            rProxima = new Rectangle(centro + 66, cy - 26, 52, 52);
            rParar = new Rectangle(centro - 186, cy - 26, 52, 52);
            rReconectar = new Rectangle(centro + 134, cy - 26, 52, 52);

            DesenharBotaoIcone(g, rParar, 0); // parar
            DesenharBotaoIcone(g, rAnterior, 1); // anterior
            using (SolidBrush b = new SolidBrush(Color.White))
                g.FillEllipse(b, rPlay);
            using (SolidBrush b = new SolidBrush(Color.FromArgb(30, 16, 60)))
            {
                int cxp = rPlay.X + rPlay.Width / 2, cyp = rPlay.Y + rPlay.Height / 2;
                if (tocando)
                {
                    g.FillRectangle(b, cxp - 13, cyp - 15, 9, 30);
                    g.FillRectangle(b, cxp + 4, cyp - 15, 9, 30);
                }
                else
                {
                    g.FillPolygon(b, new Point[] {
                        new Point(cxp - 10, cyp - 16), new Point(cxp - 10, cyp + 16),
                        new Point(cxp + 17, cyp) });
                }
            }
            DesenharBotaoIcone(g, rProxima, 2); // proxima
            DesenharBotaoIcone(g, rReconectar, 3); // reconectar
            rAleatorio = new Rectangle(centro - 258, cy - 26, 52, 52);
            rRepetir = new Rectangle(centro + 206, cy - 26, 52, 52);
            if (modoLocal)
            {
                DesenharBotaoEstado(g, rAleatorio, 0, aleatorio, "");
                DesenharBotaoEstado(g, rRepetir, 1, repetir > 0, repetir == 2 ? "1" : "");
            }
            rMaisMusicas = new Rectangle(cartao.Right - 196, cartao.Y + 22, 170, 36);
            {
                using (GraphicsPath p = Arredondado(rMaisMusicas, 18))
                using (SolidBrush b = new SolidBrush(Color.FromArgb(60, 255, 255, 255)))
                    g.FillPath(b, p);
                DesenharFone(g, new Rectangle(rMaisMusicas.X + 16, rMaisMusicas.Y + 7, 22, 22));
                using (Font f = new Font("Segoe UI", 10f, FontStyle.Bold))
                using (SolidBrush b = new SolidBrush(Color.White))
                {
                    StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                    g.DrawString("Mais músicas", f, b,
                        new Rectangle(rMaisMusicas.X + 30, rMaisMusicas.Y, rMaisMusicas.Width - 30, rMaisMusicas.Height), sf);
                }
            }

        }

        // ---------- icones desenhados (sem emoji/fonte: emoji virava
        // caixinha vazia no Windows do Luiz) ----------
        void DesenharGuia(Graphics g, Rectangle r, int tipo, string l1, string l2, bool ativa)
        {
            if (ativa)
            {
                using (GraphicsPath p = Arredondado(r, 14))
                using (SolidBrush b = new SolidBrush(Color.FromArgb(70, 170, 90, 255)))
                    g.FillPath(b, p);
            }
            if (tipo == 0) DesenharOnAir(g, new Rectangle(r.X + 5, r.Y + 13, 40, 28), ativa);
            else DesenharVinilNota(g, new Rectangle(r.X + 8, r.Y + 9, 36, 36), ativa);
            using (Font f = new Font("Segoe UI", 11f, FontStyle.Bold))
            using (SolidBrush b = new SolidBrush(ativa ? Color.White : Color.FromArgb(205, 198, 235)))
            {
                g.DrawString(l1, f, b, r.X + 50, r.Y + 7);
                g.DrawString(l2, f, b, r.X + 50, r.Y + 27);
            }
        }

        // Icones das redes desenhados por codigo (GDI+), sem emoji nem
        // imagem externa: Facebook, Instagram e SoundCloud em estilo
        // neon, simples e reconheciveis.
        void DesenharIconeRede(Graphics g, Rectangle r, int tipo)
        {
            // brilho neon atras do icone
            using (GraphicsPath p = Arredondado(new Rectangle(r.X - 3, r.Y - 3, r.Width + 6, r.Height + 6), 13))
            using (SolidBrush b = new SolidBrush(Color.FromArgb(55, 190, 90, 255)))
                g.FillPath(b, p);
            if (tipo == 0)
            {
                // Facebook: quadrado arredondado azul com "f" branco
                using (GraphicsPath p = Arredondado(r, 11))
                using (LinearGradientBrush b = new LinearGradientBrush(r,
                    Color.FromArgb(45, 130, 255), Color.FromArgb(20, 70, 210), 45f))
                    g.FillPath(b, p);
                using (Font f = new Font("Segoe UI", 25f, FontStyle.Bold))
                using (SolidBrush b = new SolidBrush(Color.White))
                {
                    StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                    g.DrawString("f", f, b, new Rectangle(r.X, r.Y + 3, r.Width, r.Height), sf);
                }
            }
            else if (tipo == 1)
            {
                // Instagram: gradiente roxo/rosa/laranja com camera branca
                using (GraphicsPath p = Arredondado(r, 11))
                using (LinearGradientBrush b = new LinearGradientBrush(r,
                    Color.FromArgb(150, 60, 255), Color.FromArgb(255, 140, 40), 45f))
                    g.FillPath(b, p);
                using (GraphicsPath p = Arredondado(r, 11))
                using (SolidBrush b = new SolidBrush(Color.FromArgb(90, 255, 60, 160)))
                    g.FillPath(b, p);
                Rectangle cam = new Rectangle(r.X + 9, r.Y + 9, 22, 22);
                using (GraphicsPath p = Arredondado(cam, 7))
                using (Pen pen = new Pen(Color.White, 2.4f))
                    g.DrawPath(pen, p);
                using (Pen pen = new Pen(Color.White, 2.4f))
                    g.DrawEllipse(pen, r.X + 15, r.Y + 15, 10, 10);
                using (SolidBrush b = new SolidBrush(Color.White))
                    g.FillEllipse(b, r.X + 27, r.Y + 12, 4, 4);
            }
            else
            {
                // SoundCloud: laranja com barrinhas de som e nuvem branca
                using (GraphicsPath p = Arredondado(r, 11))
                using (LinearGradientBrush b = new LinearGradientBrush(r,
                    Color.FromArgb(255, 150, 40), Color.FromArgb(255, 85, 0), 45f))
                    g.FillPath(b, p);
                using (SolidBrush b = new SolidBrush(Color.White))
                {
                    // barrinhas a esquerda
                    g.FillRectangle(b, r.X + 7, r.Y + 20, 3, 8);
                    g.FillRectangle(b, r.X + 11, r.Y + 16, 3, 12);
                    g.FillRectangle(b, r.X + 15, r.Y + 13, 3, 15);
                    // nuvem a direita
                    g.FillEllipse(b, r.X + 17, r.Y + 17, 12, 11);
                    g.FillEllipse(b, r.X + 22, r.Y + 13, 11, 13);
                    g.FillRectangle(b, r.X + 18, r.Y + 22, 15, 6);
                }
            }
            using (GraphicsPath p = Arredondado(r, 11))
            using (Pen pen = new Pen(Color.FromArgb(150, 255, 255, 255), 1.1f))
                g.DrawPath(pen, p);
        }

        // Selo ON AIR neon: retangulo vermelho/rosa com brilho, pontinho
        // pulsante e texto branco. Legivel e sem depender de fonte emoji.
        void DesenharOnAir(Graphics g, Rectangle r, bool ativa)
        {
            // Selo isolado: se algo falhar, desenha o basico.
            try
            {
            int pulso = (int)(90 + 70 * Math.Abs(Math.Sin(eqFase * 1.6)));
            using (GraphicsPath p = Arredondado(new Rectangle(r.X - 3, r.Y - 3, r.Width + 6, r.Height + 6), 9))
            using (SolidBrush b = new SolidBrush(Color.FromArgb(ativa ? pulso : 45, 255, 45, 110)))
                g.FillPath(b, p);
            using (GraphicsPath p = Arredondado(r, 7))
            {
                using (LinearGradientBrush b = new LinearGradientBrush(r,
                    Color.FromArgb(255, 40, 90), Color.FromArgb(190, 20, 160), 45f))
                    g.FillPath(b, p);
                using (Pen pen = new Pen(Color.FromArgb(220, 255, 190, 225), 1.2f))
                    g.DrawPath(pen, p);
            }
            // "ON" e "AIR" em duas linhas, medidos e centrados: numa
            // linha so o texto vazava nas bordas do selinho (40px).
            // Pontinho pulsante ao lado do "ON", sem empurrar o texto.
            using (Font f = new Font("Segoe UI", 8.5f, FontStyle.Bold))
            using (SolidBrush b = new SolidBrush(Color.White))
            {
                SizeF tamOn = g.MeasureString("ON", f);
                SizeF tamAir = g.MeasureString("AIR", f);
                float centroX = r.X + r.Width / 2f;
                float larguraGrupo = 7 + 3 + tamOn.Width; // pontinho + respiro + ON
                float xGrupo = centroX - larguraGrupo / 2f;
                using (SolidBrush bp = new SolidBrush(Color.FromArgb(ativa ? 255 : 170, 255, 255, 255)))
                    g.FillEllipse(bp, xGrupo, r.Y + 4.5f, 7, 7);
                g.DrawString("ON", f, b, xGrupo + 10, r.Y + 1);
                g.DrawString("AIR", f, b, centroX - tamAir.Width / 2f, r.Y + 14);
            }
                    }
            catch
            {
                try
                {
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(220, 40, 90)))
                        g.FillRectangle(b, r);
                    using (Font f = new Font("Segoe UI", 8f, FontStyle.Bold))
                    using (SolidBrush b = new SolidBrush(Color.White))
                        g.DrawString("ON AIR", f, b, r.X + 2, r.Y + 8);
                }
                catch { }
            }
        }

        // Disco de vinil com nota musical neon por cima
        void DesenharVinilNota(Graphics g, Rectangle r, bool ativa)
        {
            using (SolidBrush b = new SolidBrush(Color.FromArgb(18, 14, 34)))
                g.FillEllipse(b, r);
            using (Pen pen = new Pen(Color.FromArgb(ativa ? 230 : 150, 190, 120, 255), 1.6f))
                g.DrawEllipse(pen, r);
            using (Pen pen = new Pen(Color.FromArgb(70, 200, 170, 255), 1f))
            {
                g.DrawEllipse(pen, r.X + 5, r.Y + 5, r.Width - 10, r.Height - 10);
                g.DrawEllipse(pen, r.X + 9, r.Y + 9, r.Width - 18, r.Height - 18);
            }
            DesenharNota(g, new Rectangle(r.X + 11, r.Y + 7, 17, 22),
                ativa ? Color.FromArgb(255, 90, 220) : Color.FromArgb(215, 130, 255));
        }

        // Nota musical (duas colcheias ligadas) desenhada
        void DesenharNota(Graphics g, Rectangle r, Color cor)
        {
            using (SolidBrush b = new SolidBrush(cor))
            using (Pen pen = new Pen(cor, Math.Max(2f, r.Width / 8f)))
            {
                int x1 = r.X + r.Width / 4, x2 = r.Right - 3;
                int yTopo = r.Y + 2, yBase = r.Bottom - 5;
                g.DrawLine(pen, x1, yTopo + 3, x1, yBase);
                g.DrawLine(pen, x2, yTopo, x2, yBase - 3);
                g.FillPolygon(b, new Point[] {
                    new Point(x1 - 1, yTopo), new Point(x2 + 1, yTopo - 3),
                    new Point(x2 + 1, yTopo + 4), new Point(x1 - 1, yTopo + 7) });
                GraphicsState estado = g.Save();
                g.TranslateTransform(x1 - 4, yBase - 3);
                g.RotateTransform(-18f);
                g.FillEllipse(b, 0, 0, Math.Max(7, r.Width / 2), Math.Max(5, r.Height / 4));
                g.Restore(estado);
                estado = g.Save();
                g.TranslateTransform(x2 - 6, yBase - 6);
                g.RotateTransform(-18f);
                g.FillEllipse(b, 0, 0, Math.Max(7, r.Width / 2), Math.Max(5, r.Height / 4));
                g.Restore(estado);
            }
        }

        void DesenharCamera(Graphics g, Rectangle r)
        {
            using (Pen pen = new Pen(Color.White, 1.6f))
            {
                using (GraphicsPath p = Arredondado(r, 3)) g.DrawPath(pen, p);
                g.DrawEllipse(pen, r.X + r.Width / 2 - 3, r.Y + r.Height / 2 - 3, 6, 6);
                g.DrawLine(pen, r.X + 3, r.Y, r.X + 5, r.Y - 2);
                g.DrawLine(pen, r.X + 5, r.Y - 2, r.X + 9, r.Y - 2);
                g.DrawLine(pen, r.X + 9, r.Y - 2, r.X + 11, r.Y);
            }
        }

        void DesenharPasta(Graphics g, Rectangle r)
        {
            using (SolidBrush b = new SolidBrush(Color.FromArgb(255, 205, 90)))
            {
                g.FillPolygon(b, new Point[] {
                    new Point(r.X, r.Bottom), new Point(r.X, r.Y + 3),
                    new Point(r.X + 8, r.Y + 3), new Point(r.X + 11, r.Y + 7),
                    new Point(r.Right, r.Y + 7), new Point(r.Right, r.Bottom) });
            }
            using (SolidBrush b = new SolidBrush(Color.FromArgb(255, 225, 140)))
                g.FillRectangle(b, r.X, r.Y + 9, r.Width, r.Height - 9);
        }

        void DesenharFone(Graphics g, Rectangle r)
        {
            using (Pen pen = new Pen(Color.FromArgb(255, 140, 235), 2.6f))
                g.DrawArc(pen, r.X + 2, r.Y, r.Width - 4, r.Height, 180, 180);
            using (SolidBrush b = new SolidBrush(Color.FromArgb(190, 90, 255)))
            {
                using (GraphicsPath p = Arredondado(new Rectangle(r.X, r.Y + r.Height / 2 - 2, 6, 11), 3))
                    g.FillPath(b, p);
                using (GraphicsPath p = Arredondado(new Rectangle(r.Right - 6, r.Y + r.Height / 2 - 2, 6, 11), 3))
                    g.FillPath(b, p);
            }
        }

        void DesenharAltoFalante(Graphics g, Rectangle r, bool mudo)
        {
            using (SolidBrush b = new SolidBrush(Color.White))
                g.FillPolygon(b, new Point[] {
                    new Point(r.X, r.Y + 7), new Point(r.X + 5, r.Y + 7),
                    new Point(r.X + 12, r.Y + 2), new Point(r.X + 12, r.Bottom - 2),
                    new Point(r.X + 5, r.Bottom - 7), new Point(r.X, r.Bottom - 7) });
            if (mudo)
            {
                using (Pen pen = new Pen(Color.FromArgb(255, 110, 150), 2.2f))
                {
                    g.DrawLine(pen, r.X + 15, r.Y + 5, r.Right - 1, r.Bottom - 5);
                    g.DrawLine(pen, r.Right - 1, r.Y + 5, r.X + 15, r.Bottom - 5);
                }
            }
            else
            {
                using (Pen pen = new Pen(Color.FromArgb(160, 220, 255), 2f))
                {
                    g.DrawArc(pen, r.X + 11, r.Y + 4, 8, r.Height - 8, -55, 110);
                    g.DrawArc(pen, r.X + 13, r.Y + 1, 11, r.Height - 2, -55, 110);
                }
            }
        }

        // tipo: 0 parar, 1 anterior, 2 proxima, 3 reconectar
        void DesenharBotaoIcone(Graphics g, Rectangle r, int tipo)
        {
            int cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2;
            using (SolidBrush b = new SolidBrush(Color.FromArgb(235, 230, 255)))
            using (Pen pen = new Pen(Color.FromArgb(235, 230, 255), 3f))
            {
                if (tipo == 0) g.FillRectangle(b, cx - 8, cy - 8, 16, 16);
                else if (tipo == 1)
                {
                    g.FillRectangle(b, cx - 13, cy - 10, 4, 20);
                    g.FillPolygon(b, new Point[] {
                        new Point(cx + 11, cy - 11), new Point(cx + 11, cy + 11),
                        new Point(cx - 7, cy) });
                }
                else if (tipo == 2)
                {
                    g.FillRectangle(b, cx + 9, cy - 10, 4, 20);
                    g.FillPolygon(b, new Point[] {
                        new Point(cx - 11, cy - 11), new Point(cx - 11, cy + 11),
                        new Point(cx + 7, cy) });
                }
                else
                {
                    g.DrawArc(pen, cx - 11, cy - 11, 22, 22, -40, 290);
                    g.FillPolygon(b, new Point[] {
                        new Point(cx + 13, cy - 14), new Point(cx + 4, cy - 12),
                        new Point(cx + 10, cy - 4) });
                }
            }
        }

        // tipo: 0 aleatorio (setas cruzadas), 1 repetir (setas em ciclo)
        void DesenharBotaoEstado(Graphics g, Rectangle r, int tipo, bool ativo, string selo)
        {
            if (ativo)
            {
                using (SolidBrush b = new SolidBrush(Color.FromArgb(90, 190, 90, 255)))
                    g.FillEllipse(b, r.X + 4, r.Y + 4, r.Width - 8, r.Height - 8);
            }
            int cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2;
            Color cor = ativo ? Color.White : Color.FromArgb(170, 162, 205);
            using (Pen pen = new Pen(cor, 2.6f))
            using (SolidBrush b = new SolidBrush(cor))
            {
                if (tipo == 0)
                {
                    // duas setas se cruzando
                    using (GraphicsPath p = new GraphicsPath())
                    {
                        p.AddBezier(cx - 13, cy - 8, cx - 2, cy - 8, cx + 2, cy + 8, cx + 10, cy + 8);
                        g.DrawPath(pen, p);
                    }
                    using (GraphicsPath p = new GraphicsPath())
                    {
                        p.AddBezier(cx - 13, cy + 8, cx - 2, cy + 8, cx + 2, cy - 8, cx + 10, cy - 8);
                        g.DrawPath(pen, p);
                    }
                    g.FillPolygon(b, new Point[] {
                        new Point(cx + 16, cy + 8), new Point(cx + 8, cy + 4), new Point(cx + 8, cy + 12) });
                    g.FillPolygon(b, new Point[] {
                        new Point(cx + 16, cy - 8), new Point(cx + 8, cy - 12), new Point(cx + 8, cy - 4) });
                }
                else
                {
                    g.DrawArc(pen, cx - 12, cy - 9, 24, 18, 30, 250);
                    g.FillPolygon(b, new Point[] {
                        new Point(cx + 15, cy - 3), new Point(cx + 6, cy - 6), new Point(cx + 10, cy + 3) });
                    g.DrawArc(pen, cx - 12, cy - 9, 24, 18, 210, 120);
                    g.FillPolygon(b, new Point[] {
                        new Point(cx - 15, cy + 3), new Point(cx - 6, cy + 6), new Point(cx - 10, cy - 3) });
                }
            }
            if (!string.IsNullOrEmpty(selo))
                using (Font f = new Font("Segoe UI", 9f, FontStyle.Bold))
                using (SolidBrush b = new SolidBrush(Color.FromArgb(255, 170, 230)))
                    g.DrawString(selo, f, b, r.Right - 14, r.Bottom - 16);
            if (ativo)
                using (SolidBrush b = new SolidBrush(Color.FromArgb(255, 90, 220)))
                    g.FillEllipse(b, r.X + r.Width / 2 - 3, r.Bottom - 4, 6, 6);
        }

        void DesenharTextoLimitado(Graphics g, string texto, Font fonte, Color cor, Rectangle area, int maxLinhas)
        {
            using (fonte)
            using (SolidBrush b = new SolidBrush(cor))
            {
                StringFormat sf = new StringFormat();
                sf.Trimming = StringTrimming.EllipsisCharacter;
                sf.FormatFlags = StringFormatFlags.LineLimit;
                g.DrawString(texto ?? "", fonte, b, area, sf);
            }
        }

        static string FormatarTempo(double segundos)
        {
            if (segundos < 0 || double.IsNaN(segundos)) segundos = 0;
            TimeSpan t = TimeSpan.FromSeconds(segundos);
            return t.Hours > 0
                ? string.Format("{0}:{1:00}:{2:00}", t.Hours, t.Minutes, t.Seconds)
                : string.Format("{0}:{1:00}", t.Minutes, t.Seconds);
        }

        // ---------- cliques ----------
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Point p = e.Location;
            if (rPlay.Contains(p))
            {
                if (tocando) Pausar();
                else if (modoLocal)
                {
                    if (indiceSelecionado >= 0 && indiceSelecionado != indiceLocal) TocarLocal(indiceSelecionado);
                    else if (indiceLocal >= 0)
                    {
                        querTocarLocal = true; retomouPlayLocal = false;
                        falhasLocaisSeguidas = 0; puloAgendado = false;
                        erroLocalPendente = null;
                        inicioFaixaLocal = DateTime.Now; inicioTentativaLocal = DateTime.Now;
                        ultimaRetentativaPlay = DateTime.Now;
                        if (motorLocalAtual != 0)
                        {
                            RetomarMotorReserva(); // continua no codec que abriu
                            status = "Abrindo a música...";
                        }
                        else if (tocador == null)
                        {
                            TocarLocal(indiceLocal); // sem WMPlayer: motores reserva
                        }
                        else try
                        {
                            tentativasAberturaLocal = 0;
                            tocador.settings.mute = false;
                            // Play no fim da lista/faixa: recomeca do inicio
                            // em vez de acabar de novo na hora.
                            if (duracaoLocal > 0 && posicaoLocal >= duracaoLocal - 0.5)
                            {
                                tocador.controls.currentPosition = 0;
                                posicaoLocal = 0; maiorPosicaoLocal = 0; faixaLocalTocou = false;
                            }
                            tocador.controls.play();
                        }
                        catch { }
                        status = "Abrindo a música...";
                    }
                    else if (musicas.Count > 0) TocarLocal(0);
                    else EscolherPasta();
                }
                else TocarRadio();
            }
            else if (rParar.Contains(p)) Parar();
            else if (rAnterior.Contains(p) && modoLocal && indiceLocal > 0) TocarLocal(indiceLocal - 1);
            else if (rProxima.Contains(p) && modoLocal && musicas.Count > 0)
            {
                if (aleatorio && musicas.Count > 1)
                {
                    int prox; do { prox = sorteio.Next(musicas.Count); } while (prox == indiceLocal);
                    TocarLocal(prox);
                }
                else if (indiceLocal + 1 < musicas.Count) TocarLocal(indiceLocal + 1);
            }
            else if (modoLocal && rAleatorio.Contains(p)) { aleatorio = !aleatorio; status = aleatorio ? "Aleatório ligado" : "Aleatório desligado"; }
            else if (modoLocal && rRepetir.Contains(p))
            {
                repetir = (repetir + 1) % 3;
                status = repetir == 0 ? "Repetir desligado" : repetir == 1 ? "Repetir tudo" : "Repetir esta música";
            }
            else if (rMaisMusicas.Contains(p)) { try { Process.Start(URL_MAIS_MUSICAS); } catch { } }
            else if (rReconectar.Contains(p) && !modoLocal) TocarRadio();
            else if (rGuiaRadio.Contains(p)) { modoLocal = false; Invalidate(); }
            else if (rGuiaLocal.Contains(p))
            {
                modoLocal = true;
                if (querTocarRadio) { try { tocador.controls.stop(); } catch { } querTocarRadio = false; tocando = false; estadoRadio = 0; }
                Invalidate();
                // Sem musicas carregadas nesta sessao, clicar em "Minhas Musicas"
                // SEMPRE abre a janela do Explorador para escolher a pasta
                // (pre-selecionada na pasta lembrada, se houver). Antes, com uma
                // pasta lembrada no registro, o clique so abria a lista e a
                // janela nunca aparecia. Com musicas ja carregadas, o clique
                // so mostra a lista; trocar de pasta e pelo botao roxo
                // "Escolher pasta", bem visivel acima da lista.
                if (musicas.Count == 0)
                    EscolherPasta();
            }
            else if (rFoto.Contains(p))
            {
                if (e.Button == MouseButtons.Right) RestaurarFotoPadrao();
                else EscolherFoto();
            }
            else if (rNome.Contains(p))
            {
                // clicar no nome/nick abre a janelinha de nome sem
                // trocar a foto; botao direito restaura foto + nome
                if (e.Button == MouseButtons.Right) RestaurarFotoPadrao();
                else PedirNomeUsuario();
            }
            else if (modoLocal && rPasta.Contains(p)) EscolherPasta();
            else if (modoLocal && rLista.Contains(p))
            {
                if (rPolegarRolagem.Contains(p))
                {
                    arrastandoRolagem = true;
                    deslocamentoRolagem = p.Y - rPolegarRolagem.Y;
                }
                else if (rRolagem.Contains(p))
                {
                    // clique na trilha: pula a rolagem para aquele ponto
                    int visiveis = ItensVisiveisLista();
                    int maximo = Math.Max(0, musicas.Count - visiveis);
                    double f = (double)(p.Y - rRolagem.Y) / Math.Max(1, rRolagem.Height);
                    rolagemLista = (int)Math.Round(Math.Max(0, Math.Min(1, f)) * maximo);
                    LimitarRolagemLista();
                }
                else
                {
                    int indice = rolagemLista + (p.Y - rLista.Y) / AlturaItemLista;
                    if (indice >= 0 && indice < musicas.Count)
                    {
                        indiceSelecionado = indice;
                        // um clique ja toca; clicar na que ja toca nao recomeca
                        if (!(indice == indiceLocal && tocando)) TocarLocal(indice);
                    }
                }
            }
            else if (rVolume.Contains(p)) { arrastandoVolume = true; AjustarVolume(p); }
            else if (modoLocal && rProgresso.Contains(p)) { arrastandoProgresso = true; AjustarProgresso(p); }
            else
            {
                foreach (RedeSocial rede in redes)
                    if (rede.Area.Contains(p))
                    {
                        try { Process.Start(rede.Url); } catch { }
                        break;
                    }
            }
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (arrastandoVolume) AjustarVolume(e.Location);
            if (arrastandoProgresso) AjustarProgresso(e.Location);
            if (arrastandoRolagem && rRolagem.Height > 0)
            {
                int visiveis = ItensVisiveisLista();
                int maximo = Math.Max(0, musicas.Count - visiveis);
                int alturaPolegar = Math.Max(36, rRolagem.Height * visiveis / Math.Max(1, musicas.Count));
                double f = (double)(e.Location.Y - deslocamentoRolagem - rRolagem.Y)
                    / Math.Max(1, rRolagem.Height - alturaPolegar);
                rolagemLista = (int)Math.Round(Math.Max(0, Math.Min(1, f)) * maximo);
                LimitarRolagemLista();
                Invalidate();
            }
            Point p = e.Location;
            bool clicavel = rFoto.Contains(p) || rNome.Contains(p) || rGuiaRadio.Contains(p) || rGuiaLocal.Contains(p)
                || rPlay.Contains(p) || rMaisMusicas.Contains(p)
                || (modoLocal && (rPasta.Contains(p) || rLista.Contains(p)));
            RedeSocial redeSobMouse = null;
            foreach (RedeSocial rede in redes)
                if (rede.Area.Contains(p)) { redeSobMouse = rede; break; }
            if (redeSobMouse != null) clicavel = true;
            Cursor = clicavel ? Cursors.Hand : Cursors.Default;
            if ((rFoto.Contains(p) || rNome.Contains(p)) && !dicaFotoVisivel)
            {
                dicaFotoVisivel = true;
                dicaRedeAtual = "";
                dicaFoto.Show("Clique na foto para trocar foto e nome/nick; clique no nome para trocar só o nome (botão direito volta à foto padrão e limpa o nome)", this,
                    rFoto.Right + 8, rFoto.Y + 18, 4500);
            }
            else if (redeSobMouse != null && dicaRedeAtual != redeSobMouse.Nome)
            {
                dicaFotoVisivel = false;
                dicaRedeAtual = redeSobMouse.Nome;
                dicaFoto.Show(redeSobMouse.Nome, this,
                    redeSobMouse.Area.Right + 8, redeSobMouse.Area.Y + 10, 2500);
            }
            else if (!rFoto.Contains(p) && !rNome.Contains(p) && redeSobMouse == null && (dicaFotoVisivel || dicaRedeAtual.Length > 0))
            {
                dicaFotoVisivel = false;
                dicaRedeAtual = "";
                dicaFoto.Hide(this);
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (arrastandoProgresso && modoLocal && (tocador != null || motorLocalAtual != 0))
            {
                if (motorLocalAtual != 0) BuscarMotorReserva(posicaoLocal);
                else try { tocador.controls.currentPosition = posicaoLocal; } catch { }
                // A maior posicao passa a ser o ponto do seek: arrastar
                // ate o fim avanca para a proxima; voltar para tras nao
                // deixa um "perto do fim" antigo disparar avanco errado.
                maiorPosicaoLocal = posicaoLocal;
            }
            arrastandoVolume = false; arrastandoProgresso = false; arrastandoRolagem = false;
            SalvarRegistro();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (!modoLocal || !rLista.Contains(e.Location) || musicas.Count == 0) return;
            int passos = e.Delta / 120;
            if (passos == 0) passos = e.Delta > 0 ? 1 : -1;
            rolagemLista -= passos * 3;
            LimitarRolagemLista();
            Invalidate();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (!modoLocal || musicas.Count == 0) return;
            int novo = indiceSelecionado;
            if (e.KeyCode == Keys.Down) novo++;
            else if (e.KeyCode == Keys.Up) novo--;
            else if (e.KeyCode == Keys.PageDown) novo += ItensVisiveisLista();
            else if (e.KeyCode == Keys.PageUp) novo -= ItensVisiveisLista();
            else if (e.KeyCode == Keys.Home) novo = 0;
            else if (e.KeyCode == Keys.End) novo = musicas.Count - 1;
            else if ((e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) && indiceSelecionado >= 0)
            {
                TocarLocal(indiceSelecionado);
                e.Handled = true;
                Invalidate();
                return;
            }
            else return;
            if (novo < 0) novo = 0;
            if (novo >= musicas.Count) novo = musicas.Count - 1;
            indiceSelecionado = novo;
            GarantirItemVisivel(novo);
            e.Handled = true;
            Invalidate();
        }

        void AjustarVolume(Point p)
        {
            double f = (double)(p.X - rVolume.X) / Math.Max(1, rVolume.Width);
            volume = (int)Math.Round(Math.Max(0, Math.Min(1, f)) * 100);
            try { if (tocador != null) tocador.settings.volume = volume; } catch { }
            AplicarVolumeReserva();
            Invalidate();
        }

        void AjustarProgresso(Point p)
        {
            double f = (double)(p.X - rProgresso.X) / Math.Max(1, rProgresso.Width);
            posicaoLocal = Math.Max(0, Math.Min(1, f)) * duracaoLocal;
            Invalidate();
        }
    }

    // Interfaces COM do DirectShow (quartz.dll, ja vem no Windows desde
    // o XP/7): motor reserva de reproducao local. Declaradas a mao, na
    // ordem exata da vtable, sem biblioteca externa. So os metodos que
    // o programa usa tem assinatura detalhada; os demais sao espacos
    // reservados (IntPtr) para manter a ordem.
    [ComImport]
    [Guid("56A868A9-0AD4-11CE-B03A-0020AF0BA770")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IGraphBuilderDS
    {
        // IFilterGraph
        [PreserveSig] int AddFilter(IntPtr pFilter, [MarshalAs(UnmanagedType.LPWStr)] string pName);
        [PreserveSig] int RemoveFilter(IntPtr pFilter);
        [PreserveSig] int EnumFilters(out IntPtr ppEnum);
        [PreserveSig] int FindFilterByName([MarshalAs(UnmanagedType.LPWStr)] string pName, out IntPtr ppFilter);
        [PreserveSig] int ConnectDirect(IntPtr ppinOut, IntPtr ppinIn, IntPtr pmt);
        [PreserveSig] int Reconnect(IntPtr ppin);
        [PreserveSig] int Disconnect(IntPtr ppin);
        [PreserveSig] int SetDefaultSyncSource();
        // IGraphBuilder
        [PreserveSig] int Connect(IntPtr ppinOut, IntPtr ppinIn);
        [PreserveSig] int Render(IntPtr ppinOut);
        [PreserveSig] int RenderFile([MarshalAs(UnmanagedType.LPWStr)] string lpcwstrFile,
            [MarshalAs(UnmanagedType.LPWStr)] string lpcwstrPlayList);
        [PreserveSig] int AddSourceFilter([MarshalAs(UnmanagedType.LPWStr)] string lpcwstrFileName,
            [MarshalAs(UnmanagedType.LPWStr)] string lpcwstrFilterName, out IntPtr ppFilter);
        [PreserveSig] int SetLogFile(IntPtr hFile);
        [PreserveSig] int Abort();
        [PreserveSig] int ShouldOperationContinue();
    }

    [ComImport]
    [Guid("56A868B1-0AD4-11CE-B03A-0020AF0BA770")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMediaControlDS
    {
        [PreserveSig] int Run();
        [PreserveSig] int Pause();
        [PreserveSig] int Stop();
        [PreserveSig] int GetState(int msTimeout, out int pfs);
        [PreserveSig] int RenderFile(IntPtr strFilename);
        [PreserveSig] int AddSourceFilter(IntPtr strFilename, out IntPtr ppUnk);
        [PreserveSig] int get_FilterCollection(out IntPtr ppUnk);
        [PreserveSig] int get_RegFilterCollection(out IntPtr ppUnk);
        [PreserveSig] int StopWhenReady();
    }

    [ComImport]
    [Guid("36B73880-C2C8-11CF-8B46-00805F6CBBEA")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMediaSeekingDS
    {
        [PreserveSig] int GetCapabilities(out uint pCapabilities);
        [PreserveSig] int CheckCapabilities(ref uint pCapabilities);
        [PreserveSig] int IsFormatSupported(ref Guid pFormat);
        [PreserveSig] int QueryPreferredFormat(out Guid pFormat);
        [PreserveSig] int GetTimeFormat(out Guid pFormat);
        [PreserveSig] int IsUsingTimeFormat(ref Guid pFormat);
        [PreserveSig] int SetTimeFormat(ref Guid pFormat);
        [PreserveSig] int GetDuration(out long pDuration);
        [PreserveSig] int GetStopPosition(out long pStop);
        [PreserveSig] int GetCurrentPosition(out long pCurrent);
        [PreserveSig] int ConvertTimeFormat(out long pTarget, IntPtr pTargetFormat,
            long source, IntPtr pSourceFormat);
        [PreserveSig] int SetPositions(ref long pCurrent, uint dwCurrentFlags,
            ref long pStop, uint dwStopFlags);
        [PreserveSig] int GetPositions(out long pCurrent, out long pStop);
        [PreserveSig] int GetAvailable(out long pEarliest, out long pLatest);
        [PreserveSig] int SetRate(double dRate);
        [PreserveSig] int GetRate(out double pdRate);
        [PreserveSig] int GetPreroll(out long pllPreroll);
    }

    [ComImport]
    [Guid("56A868B3-0AD4-11CE-B03A-0020AF0BA770")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IBasicAudioDS
    {
        [PreserveSig] int put_Volume(int lVolume);
        [PreserveSig] int get_Volume(out int plVolume);
        [PreserveSig] int put_Balance(int lBalance);
        [PreserveSig] int get_Balance(out int plBalance);
    }

    [ComImport]
    [Guid("56A868B6-0AD4-11CE-B03A-0020AF0BA770")] // IMediaEvent
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMediaEventExDS
    {
        // IMediaEvent
        [PreserveSig] int GetEventHandle(out IntPtr hEvent);
        [PreserveSig] int GetEvent(out int lEventCode, out IntPtr lParam1,
            out IntPtr lParam2, int msTimeout);
        [PreserveSig] int WaitForCompletion(int msTimeout, out int pEvCode);
        [PreserveSig] int CancelDefaultHandling(int lEvCode);
        [PreserveSig] int RestoreDefaultHandling(int lEvCode);
        [PreserveSig] int FreeEventParams(int lEvCode, IntPtr lParam1, IntPtr lParam2);
    }

    [ComImport]
    [Guid("56A868B4-0AD4-11CE-B03A-0020AF0BA770")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IVideoWindowDS
    {
        [PreserveSig] int put_Caption(IntPtr strCaption);
        [PreserveSig] int get_Caption(out IntPtr strCaption);
        [PreserveSig] int put_WindowStyle(int windowStyle);
        [PreserveSig] int get_WindowStyle(out int windowStyle);
        [PreserveSig] int put_WindowStyleEx(int windowStyleEx);
        [PreserveSig] int get_WindowStyleEx(out int windowStyleEx);
        [PreserveSig] int put_AutoShow(int autoShow);
        [PreserveSig] int get_AutoShow(out int autoShow);
        [PreserveSig] int put_WindowState(int windowState);
        [PreserveSig] int get_WindowState(out int windowState);
        [PreserveSig] int put_BackgroundPalette(int backgroundPalette);
        [PreserveSig] int get_BackgroundPalette(out int backgroundPalette);
        [PreserveSig] int put_Visible(int visible);
        [PreserveSig] int get_Visible(out int visible);
    }

    // Dialogo moderno do Explorador do Windows para escolher uma pasta
    // (IFileOpenDialog com FOS_PICKFOLDERS), o mesmo visual de "Abrir" do
    // Windows 10/11. Sem biblioteca externa: so COM do proprio Windows.
    static class SeletorPastaModerno
    {
        public const int ESCOLHIDA = 1;
        public const int CANCELADA = 0;
        public const int FALHOU = -1;

        const uint FOS_PICKFOLDERS = 0x00000020;
        const uint FOS_FORCEFILESYSTEM = 0x00000040;
        const uint FOS_PATHMUSTEXIST = 0x00000800;
        const uint SIGDN_FILESYSPATH = 0x80058000;
        const int HRESULT_CANCELADO = unchecked((int)0x800704C7);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
        static extern void SHCreateItemFromParsingName(
            [MarshalAs(UnmanagedType.LPWStr)] string caminho, IntPtr pbc,
            ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out IShellItem item);

        public static int Mostrar(IntPtr janelaDona, string pastaInicial, out string escolhida)
        {
            escolhida = null;
            IFileOpenDialog dialogo = null;
            IShellItem itemInicial = null;
            IShellItem resultado = null;
            try
            {
                dialogo = (IFileOpenDialog)new FileOpenDialog();
                uint opcoes;
                dialogo.GetOptions(out opcoes);
                dialogo.SetOptions(opcoes | FOS_PICKFOLDERS | FOS_FORCEFILESYSTEM | FOS_PATHMUSTEXIST);
                dialogo.SetTitle("Escolha a pasta onde estão as suas músicas");
                dialogo.SetOkButtonLabel("Usar esta pasta");
                if (!string.IsNullOrEmpty(pastaInicial) && Directory.Exists(pastaInicial))
                {
                    try
                    {
                        Guid iid = typeof(IShellItem).GUID;
                        SHCreateItemFromParsingName(pastaInicial, IntPtr.Zero, ref iid, out itemInicial);
                        if (itemInicial != null) dialogo.SetFolder(itemInicial);
                    }
                    catch { /* pasta inicial invalida: abre na pasta padrao */ }
                }
                int hr = dialogo.Show(janelaDona);
                if (hr == HRESULT_CANCELADO) return CANCELADA;
                if (hr < 0) return FALHOU;
                dialogo.GetResult(out resultado);
                if (resultado == null) return FALHOU;
                IntPtr texto;
                resultado.GetDisplayName(SIGDN_FILESYSPATH, out texto);
                try { escolhida = Marshal.PtrToStringUni(texto); }
                finally { if (texto != IntPtr.Zero) Marshal.FreeCoTaskMem(texto); }
                return string.IsNullOrEmpty(escolhida) ? FALHOU : ESCOLHIDA;
            }
            catch
            {
                return FALHOU; // quem chamou tenta o seletor classico
            }
            finally
            {
                if (resultado != null) Marshal.ReleaseComObject(resultado);
                if (itemInicial != null) Marshal.ReleaseComObject(itemInicial);
                if (dialogo != null) Marshal.ReleaseComObject(dialogo);
            }
        }
    }

    [ComImport]
    [Guid("DC1C5A9C-E88A-4DDE-A5A1-60F82A20AEF7")]
    class FileOpenDialog { }

    [ComImport]
    [Guid("42F85136-DB7E-439C-85F1-E4075D135FC8")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IFileDialog
    {
        [PreserveSig] int Show(IntPtr janelaDona);
        void SetFileTypes(uint cFileTypes, IntPtr rgFilterSpec);
        void SetFileTypeIndex(uint iFileType);
        void GetFileTypeIndex(out uint piFileType);
        void Advise(IntPtr pfde, out uint pdwCookie);
        void Unadvise(uint dwCookie);
        void SetOptions(uint fos);
        void GetOptions(out uint pfos);
        void SetDefaultFolder(IShellItem psi);
        void SetFolder(IShellItem psi);
        void GetFolder(out IShellItem ppsi);
        void GetCurrentSelection(out IShellItem ppsi);
        void SetFileName([MarshalAs(UnmanagedType.LPWStr)] string pszName);
        void GetFileName([MarshalAs(UnmanagedType.LPWStr)] out string pszName);
        void SetTitle([MarshalAs(UnmanagedType.LPWStr)] string pszTitle);
        void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)] string pszText);
        void SetFileNameLabel([MarshalAs(UnmanagedType.LPWStr)] string pszLabel);
        void GetResult(out IShellItem ppsi);
        void AddPlace(IShellItem psi, int fdap);
        void SetDefaultExtension([MarshalAs(UnmanagedType.LPWStr)] string pszDefaultExtension);
        void Close(int hr);
        void SetClientGuid(ref Guid guid);
        void ClearClientData();
        void SetFilter(IntPtr pFilter);
    }

    [ComImport]
    [Guid("D57C7288-D4AD-4768-BE02-9D969532D960")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IFileOpenDialog : IFileDialog
    {
        void GetResults(out IntPtr ppenum);
        void GetSelectedItems(out IntPtr ppsai);
    }

    [ComImport]
    [Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItem
    {
        void BindToHandler(IntPtr pbc, ref Guid bhid, ref Guid riid, out IntPtr ppv);
        void GetParent(out IShellItem ppsi);
        void GetDisplayName(uint sigdnName, out IntPtr ppszName);
        void GetAttributes(uint sfgaoMask, out uint psfgaoAttribs);
        void Compare(IShellItem psi, uint hint, out int piOrder);
    }
}
