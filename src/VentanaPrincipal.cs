// VentanaPrincipal.cs
// La ventana del Explorador CSDb, construida en código C# sin XAML.
//
// Distribución:
//   - Cabecera azul oscuro (guiño al C64): título, fuente
//     (en línea / carpeta local) y botones de carpeta, caché,
//     VICE y MiSTer (diálogo de conexión por red).
//   - Barra de herramientas: mes (en línea) o filtro de mes
//     (local), buscador dentro del mes con botón «Buscar en
//     todo CSDb» (búsqueda global por demo y grupo, v1.4),
//     filtro de tipo y de grupo, contador.
//   - Izquierda: lista de demos. Doble clic = descargar si hace
//     falta y lanzar en el destino elegido (VICE o MiSTer).
//   - Derecha: ficha de la demo seleccionada con captura (en
//     línea), datos, créditos, selector de destino y botones de
//     lanzar/descargar/ficha web, y lista de ficheros o enlaces.
//   - Barra de estado abajo: qué está pasando y errores claros.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.Threading;

namespace ExploradorCSDb;

public class VentanaPrincipal : Window
{
    // ---------- Colores (claro y oscuro) ----------
    // Las brochas son siempre las MISMAS instancias: al cambiar
    // de tema solo se les cambia el Color y toda la ventana se
    // repinta sola, sin reconstruir controles. El tema Fluent
    // de Avalonia (combos, buscador, listas, menús) cambia a
    // la vez con RequestedThemeVariant. El texto de los
    // botones de cabecera y del verde de lanzar sigue blanco
    // fijado en su TextBlock en ambos temas (fallo de hover en
    // macOS del 2026-12-27: no reintroducirlo).
    private static readonly SolidColorBrush Fondo = Brocha("#F4F4FA");
    private static readonly SolidColorBrush Tarjeta = Brocha("#FFFFFF");
    private static readonly SolidColorBrush Texto = Brocha("#14142B");
    private static readonly SolidColorBrush Secundario = Brocha("#5A5A7A");
    private static readonly SolidColorBrush Borde = Brocha("#D8D8EA");
    private static readonly SolidColorBrush Cabecera = Brocha("#23235F");
    private static readonly SolidColorBrush Acento = Brocha("#4040C0");
    private static readonly SolidColorBrush Verde = Brocha("#1E8E4F");
    private static readonly SolidColorBrush Rojo = Brocha("#C0392B");
    private static readonly SolidColorBrush SubtituloCabecera = Brocha("#B9B9E8");
    private static readonly SolidColorBrush BotonCabeceraFondo = Brocha("#3A3A7A");
    private static readonly SolidColorBrush BotonCabeceraActivo = Brocha("#4040C0");
    private static readonly SolidColorBrush BotonCabeceraHover = Brocha("#46469A");
    private static readonly SolidColorBrush BotonCabeceraPulsado = Brocha("#5555C8");
    private static readonly SolidColorBrush BotonCabeceraDesactivado = Brocha("#B9B9E8");
    private static readonly SolidColorBrush LanzarHover = Brocha("#25A85E");
    private static readonly SolidColorBrush LanzarPulsado = Brocha("#177245");

    private static SolidColorBrush Brocha(string hex)
        => new SolidColorBrush(Color.Parse(hex));

    // Aplica la paleta clara u oscura a las brochas compartidas.
    private static void AplicarPaleta(bool oscuro)
    {
        void Pon(SolidColorBrush brocha, string claro, string oscuroHex) =>
            brocha.Color = Color.Parse(oscuro ? oscuroHex : claro);
        Pon(Fondo, "#F4F4FA", "#12121F");
        Pon(Tarjeta, "#FFFFFF", "#1E1E33");
        Pon(Texto, "#14142B", "#ECECF6");
        Pon(Secundario, "#5A5A7A", "#A8A8C8");
        Pon(Borde, "#D8D8EA", "#3A3A5E");
        Pon(Cabecera, "#23235F", "#1A1A4A");
        Pon(Acento, "#4040C0", "#9A9AFF");
        Pon(Verde, "#1E8E4F", "#27AE60");
        Pon(Rojo, "#C0392B", "#FF8A80");
        Pon(SubtituloCabecera, "#B9B9E8", "#B9B9E8");
        Pon(BotonCabeceraFondo, "#3A3A7A", "#2E2E66");
        // El botón activo y el verde de lanzar llevan texto
        // blanco: su fondo se mantiene saturado en ambos temas.
        Pon(BotonCabeceraActivo, "#4040C0", "#4040C0");
        Pon(BotonCabeceraHover, "#46469A", "#3D3D85");
        Pon(BotonCabeceraPulsado, "#5555C8", "#4A4AC0");
        Pon(BotonCabeceraDesactivado, "#B9B9E8", "#8A8AC0");
        Pon(LanzarHover, "#25A85E", "#25A85E");
        Pon(LanzarPulsado, "#177245", "#177245");
    }

    // ---------- Estado ----------
    private readonly Ajustes _ajustes = Ajustes.Cargar();
    private readonly ClienteCsdb _cliente;
    private readonly ViceLanzador _lanzadorVice;
    private readonly MisterLanzador _lanzadorMister;
    private List<Demo> _demos = new List<Demo>();       // cargadas (mes, global o local)
    private Demo? _seleccionada;
    private bool _ocupado;                              // descargando/lanzando/buscando
    private bool _actualizandoFiltros;                  // evita bucles de combos
    // Búsqueda global en todo CSDb: mientras está activa, la
    // lista son sus resultados (no el mes) y el buscador no
    // filtra en local, porque un resultado por grupo puede no
    // llevar el texto en su nombre. Se sale eligiendo un mes,
    // con «Actualizar catálogo» o cambiando de fuente.
    private bool _busquedaGlobal;
    private string _textoBusquedaGlobal = "";
    private string? _tipoBusquedaGlobal;                // null = los 4 tipos
    private bool _refrescandoLista;                     // evita bucles al repintar filas

    // ---------- Controles ----------
    // El texto de estos botones va en un TextBlock blanco propio,
    // no como cadena: el tema Fluent recolorea el texto-cadena al
    // pulsar/enfocar (negro sobre fondo oscuro, ilegible) y ni
    // los estilos de estado lo impedían en macOS. Un TextBlock
    // con su Foreground fijado no lo toca el tema.
    private static TextBlock TextoBoton(string texto) => new TextBlock
    {
        Text = texto, Foreground = Brushes.White,
    };

    private readonly Button _botonEnLinea =
        new Button { Content = TextoBoton("En línea (CSDb)") };
    private readonly Button _botonLocal =
        new Button { Content = TextoBoton("Carpeta local") };
    // Selector de tema de la cabecera: Claro / Oscuro / Sistema.
    private readonly ComboBox _comboTema = new ComboBox
    {
        ItemsSource = new List<string> { "Claro", "Oscuro", "Sistema" },
        MinWidth = 105,
        VerticalAlignment = VerticalAlignment.Center,
    };
    private readonly ComboBox _comboMes = new ComboBox { MinWidth = 185 };
    private readonly Button _botonActualizar = new Button { Content = "Actualizar catálogo" };
    private readonly TextBox _buscador = new TextBox
    {
        Watermark = "Nombre o grupo…", MinWidth = 150,
    };
    // Búsqueda global en todo CSDb (solo en línea): el mismo
    // texto del buscador, por nombre de demo y por grupo.
    // Enter en el buscador hace lo mismo que este botón.
    private readonly Button _botonBuscarGlobal =
        new Button { Content = "Buscar en todo CSDb" };
    private readonly ComboBox _comboTipo = new ComboBox { MinWidth = 145 };
    private readonly ComboBox _comboGrupo = new ComboBox { MinWidth = 150 };
    private readonly ComboBox _comboMesFiltro = new ComboBox { MinWidth = 170 };
    private readonly TextBlock _contador = new TextBlock
    {
        Foreground = Secundario, VerticalAlignment = VerticalAlignment.Center,
    };
    private readonly ListBox _lista = new ListBox();
    private readonly StackPanel _detalle = new StackPanel { Spacing = 8 };
    private readonly TextBlock _estado = new TextBlock
    {
        TextWrapping = TextWrapping.Wrap, FontSize = 13,
    };

    public VentanaPrincipal()
    {
        _cliente = new ClienteCsdb(_ajustes);
        _lanzadorVice = new ViceLanzador(_ajustes);
        _lanzadorMister = new MisterLanzador(_ajustes);

        // Estilos de los botones de la cabecera oscura y del botón
        // verde de lanzar. Sin esto, el tema Fluent pone el texto
        // en negro al pulsar/enfocar el botón y el nombre deja de
        // leerse sobre el fondo oscuro (se vio el
        // 2026-12-27 con el botón «Carpeta…»). El texto va blanco
        // en todos los estados: normal, ratón encima, pulsado,
        // enfocado y desactivado.
        Styles.Add(new Style(x => x.OfType<Button>().Class("cabecera"))
        {
            Setters =
            {
                new Setter(Button.BackgroundProperty, BotonCabeceraFondo),
                new Setter(Button.ForegroundProperty, Brushes.White),
            },
        });
        Styles.Add(new Style(x => x.OfType<Button>().Class("cabecera")
                                   .Class("activo"))
        {
            Setters =
            {
                new Setter(Button.BackgroundProperty, BotonCabeceraActivo),
                new Setter(Button.ForegroundProperty, Brushes.White),
            },
        });
        Styles.Add(new Style(x => x.OfType<Button>().Class("cabecera")
                                   .Class(":pointerover"))
        {
            Setters =
            {
                new Setter(Button.BackgroundProperty, BotonCabeceraHover),
                new Setter(Button.ForegroundProperty, Brushes.White),
            },
        });
        Styles.Add(new Style(x => x.OfType<Button>().Class("cabecera")
                                   .Class(":pressed"))
        {
            Setters =
            {
                new Setter(Button.BackgroundProperty, BotonCabeceraPulsado),
                new Setter(Button.ForegroundProperty, Brushes.White),
            },
        });
        Styles.Add(new Style(x => x.OfType<Button>().Class("cabecera")
                                   .Class(":focus"))
        {
            Setters =
            {
                new Setter(Button.ForegroundProperty, Brushes.White),
            },
        });
        Styles.Add(new Style(x => x.OfType<Button>().Class("cabecera")
                                   .Class(":disabled"))
        {
            Setters =
            {
                new Setter(Button.ForegroundProperty, BotonCabeceraDesactivado),
            },
        });
        Styles.Add(new Style(x => x.OfType<Button>().Class("lanzar"))
        {
            Setters =
            {
                new Setter(Button.BackgroundProperty, Verde),
                new Setter(Button.ForegroundProperty, Brushes.White),
            },
        });
        Styles.Add(new Style(x => x.OfType<Button>().Class("lanzar")
                                   .Class(":pointerover"))
        {
            Setters =
            {
                new Setter(Button.BackgroundProperty, LanzarHover),
                new Setter(Button.ForegroundProperty, Brushes.White),
            },
        });
        Styles.Add(new Style(x => x.OfType<Button>().Class("lanzar")
                                   .Class(":pressed"))
        {
            Setters =
            {
                new Setter(Button.BackgroundProperty, LanzarPulsado),
                new Setter(Button.ForegroundProperty, Brushes.White),
            },
        });
        _botonEnLinea.Classes.Add("cabecera");
        _botonLocal.Classes.Add("cabecera");

        // Tema guardado (claro por defecto) aplicado antes de
        // construir la ventana; si es «Sistema», se sigue al SO
        // también cuando este cambie con la app abierta.
        _ajustes.Tema = Ajustes.NormalizarTema(_ajustes.Tema);
        AplicarTema();
        if (Application.Current != null)
            Application.Current.ActualThemeVariantChanged += (_, _) =>
            {
                if (_ajustes.Tema == "sistema") AplicarPaleta(EsOscuroEfectivo());
            };
        _comboTema.SelectedIndex = _ajustes.Tema switch
        {
            "oscuro" => 1,
            "sistema" => 2,
            _ => 0,
        };
        _comboTema.SelectionChanged += (_, _) =>
        {
            _ajustes.Tema = _comboTema.SelectedIndex switch
            {
                1 => "oscuro",
                2 => "sistema",
                _ => "claro",
            };
            _ajustes.Guardar();
            AplicarTema();
            Estado("Tema " + _ajustes.Tema + " aplicado y guardado.");
        };

        Title = "Explorador CSDb — demos C64";
        // Icono de la ventana: logo oficial de CSDb sobre el azul
        // de la app (icono/icono.png, ver generar-icono.py).
        Icon = new WindowIcon(AssetLoader.Open(
            new Uri("avares://ExploradorCSDb/icono/icono.png")));
        Width = 1180;
        Height = 780;
        MinWidth = 920;
        MinHeight = 580;
        Background = Fondo;

        Content = ConstruirDiseno();
        ConectarEventos();
        RellenarMeses();

        // Opciones de arranque por línea de comandos (pruebas y
        // accesos directos): --carpeta, --mes, --demo.
        if (OpcionesArranque.Carpeta != null)
        {
            _ajustes.Fuente = "local";
            _ajustes.CarpetaLocal = OpcionesArranque.Carpeta;
        }
        if (OpcionesArranque.Mes != null) _ajustes.Mes = OpcionesArranque.Mes;
        if (_ajustes.Mes.Length == 0)
            _ajustes.Mes = DateTime.Now.ToString("yyyy-MM");
        SeleccionarMesEnCombo(_ajustes.Mes);
        ActualizarBotonesFuente();

        Opened += async (_, _) => await CargarFuenteAsync(forzarRed: false);
    }

    // ---------- Tema claro / oscuro / sistema ----------

    // ¿Toca oscuro de verdad? Oscuro siempre; Sistema según
    // lo que diga el SO ahora mismo; Claro nunca.
    private bool EsOscuroEfectivo() => _ajustes.Tema switch
    {
        "oscuro" => true,
        "sistema" => Application.Current?.ActualThemeVariant ==
                     ThemeVariant.Dark,
        _ => false,
    };

    // Pone la variante Fluent y la paleta propia a juego.
    private void AplicarTema()
    {
        if (Application.Current != null)
            Application.Current.RequestedThemeVariant = _ajustes.Tema switch
            {
                "oscuro" => ThemeVariant.Dark,
                "sistema" => ThemeVariant.Default,
                _ => ThemeVariant.Light,
            };
        AplicarPaleta(EsOscuroEfectivo());
    }

    // ---------- Construcción del diseño ----------

    private Control ConstruirDiseno()
    {
        var raiz = new DockPanel();

        // Cabecera.
        var cabecera = new Border
        {
            Background = Cabecera,
            Padding = new Thickness(16, 10),
            Child = ConstruirCabecera(),
        };
        DockPanel.SetDock(cabecera, Dock.Top);
        raiz.Children.Add(cabecera);

        // Barra de herramientas.
        var herramientas = new Border
        {
            Background = Tarjeta,
            BorderBrush = Borde,
            BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(12, 8),
            Child = ConstruirHerramientas(),
        };
        DockPanel.SetDock(herramientas, Dock.Top);
        raiz.Children.Add(herramientas);

        // Barra de estado.
        var estado = new Border
        {
            Background = Tarjeta,
            BorderBrush = Borde,
            BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(12, 7),
            Child = _estado,
        };
        DockPanel.SetDock(estado, Dock.Bottom);
        raiz.Children.Add(estado);

        // Cuerpo: lista a la izquierda, ficha a la derecha.
        var cuerpo = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("430,*"),
            Margin = new Thickness(12),
        };
        _lista.Background = Tarjeta;
        _lista.BorderBrush = Borde;
        _lista.BorderThickness = new Thickness(1);
        _lista.ItemTemplate = new FuncDataTemplate<Demo>((demo, _) =>
        {
            // Al reciclar filas Avalonia puede pedir la plantilla
            // con null: se devuelve un control vacío.
            if (demo == null) return new TextBlock();
            var fila = new StackPanel { Margin = new Thickness(6, 4) };
            fila.Children.Add(new TextBlock
            {
                Text = demo.TextoTitulo, FontSize = 14,
                FontWeight = FontWeight.SemiBold, Foreground = Texto,
                TextTrimming = TextTrimming.CharacterEllipsis,
            });
            fila.Children.Add(new TextBlock
            {
                Text = demo.TextoSubtitulo, FontSize = 12,
                Foreground = Secundario,
                TextTrimming = TextTrimming.CharacterEllipsis,
            });
            return fila;
        });
        Grid.SetColumn(_lista, 0);
        cuerpo.Children.Add(_lista);

        var ficha = new Border
        {
            Background = Tarjeta,
            BorderBrush = Borde,
            BorderThickness = new Thickness(1),
            Margin = new Thickness(12, 0, 0, 0),
            Padding = new Thickness(16),
            Child = new ScrollViewer { Content = _detalle },
        };
        Grid.SetColumn(ficha, 1);
        cuerpo.Children.Add(ficha);
        raiz.Children.Add(cuerpo);

        MostrarDetalleVacio();
        return raiz;
    }

    private Control ConstruirCabecera()
    {
        var panel = new DockPanel();

        var titulos = new StackPanel();
        titulos.Children.Add(new TextBlock
        {
            Text = "Explorador CSDb", FontSize = 20,
            FontWeight = FontWeight.Bold, Foreground = Brushes.White,
        });
        titulos.Children.Add(new TextBlock
        {
            Text = "Demos C64 de csdb.dk · doble clic para lanzar en VICE o en la MiSTer",
            FontSize = 12, Foreground = SubtituloCabecera,
        });
        panel.Children.Add(titulos);

        var botones = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var botonCarpeta = BotonCabecera("Carpeta…");
        botonCarpeta.Click += async (_, _) => await ElegirCarpetaLocalAsync();
        var botonCache = BotonCabecera("Caché…");
        botonCache.Click += (_, _) => MostrarMenuCache(botonCache);
        var botonVice = BotonCabecera("VICE…");
        botonVice.Click += (_, _) => MostrarMenuVice(botonVice);
        var botonMister = BotonCabecera("MiSTer…");
        botonMister.Click += async (_, _) => await MostrarDialogoMisterAsync();

        botones.Children.Add(_botonEnLinea);
        botones.Children.Add(_botonLocal);
        botones.Children.Add(botonCarpeta);
        botones.Children.Add(botonCache);
        botones.Children.Add(botonVice);
        botones.Children.Add(botonMister);
        botones.Children.Add(_comboTema);
        DockPanel.SetDock(botones, Dock.Right);
        panel.Children.Add(botones);
        return panel;
    }

    // Botón de la cabecera oscura: fondo azulado y texto blanco,
    // para que se lea sobre el azul del C64.
    private static Button BotonCabecera(string texto)
    {
        // Los colores van por la clase «cabecera» (ver estilos en
        // el constructor), no como valores locales, para que el
        // texto siga blanco también al pulsar el botón.
        var boton = new Button { Content = TextoBoton(texto) };
        boton.Classes.Add("cabecera");
        return boton;
    }

    private Control ConstruirHerramientas()
    {
        // WrapPanel: con el botón de búsqueda global la barra
        // ya no cabe en ventanas estrechas; lo que sobre baja
        // a una segunda línea en vez de salirse por la derecha
        // (el contador quedaba cortado, visto en captura).
        var panel = new WrapPanel
        {
            Orientation = Orientation.Horizontal,
            ItemSpacing = 8, LineSpacing = 6,
        };
        panel.Children.Add(_comboMes);        // mes en línea
        panel.Children.Add(_botonActualizar); // recargar catálogo
        panel.Children.Add(_comboMesFiltro);  // filtro de mes en local
        panel.Children.Add(_buscador);
        panel.Children.Add(_botonBuscarGlobal); // global, solo en línea
        panel.Children.Add(_comboTipo);
        panel.Children.Add(_comboGrupo);
        panel.Children.Add(_contador);
        return panel;
    }

    private void ConectarEventos()
    {
        _botonEnLinea.Click += async (_, _) =>
        {
            _ajustes.Fuente = "enlinea";
            _ajustes.Guardar();
            ActualizarBotonesFuente();
            await CargarFuenteAsync(forzarRed: false);
        };
        _botonLocal.Click += async (_, _) =>
        {
            _ajustes.Fuente = "local";
            _ajustes.Guardar();
            ActualizarBotonesFuente();
            await CargarFuenteAsync(forzarRed: false);
        };
        _comboMes.SelectionChanged += async (_, _) =>
        {
            if (_actualizandoFiltros) return;
            string? mes = MesDelCombo();
            // En búsqueda global, elegir incluso el mismo mes
            // vuelve al catálogo de ese mes.
            if (mes == null ||
                mes == _ajustes.Mes && _demos.Count > 0 && !_busquedaGlobal)
                return;
            _ajustes.Mes = mes;
            _ajustes.Guardar();
            if (_ajustes.Fuente == "enlinea")
                await CargarFuenteAsync(forzarRed: false);
        };
        _botonActualizar.Click += async (_, _) =>
            await CargarFuenteAsync(forzarRed: true);
        _buscador.TextChanged += (_, _) => AplicarFiltros();
        // Enter en el buscador = búsqueda global (en línea);
        // sin Enter, el texto solo filtra el mes cargado.
        _buscador.KeyDown += async (_, e) =>
        {
            if (e.Key == Key.Enter && _ajustes.Fuente == "enlinea")
            {
                e.Handled = true;
                await BuscarGlobalAsync();
            }
        };
        _botonBuscarGlobal.Click += async (_, _) => await BuscarGlobalAsync();
        _comboTipo.SelectionChanged += async (_, _) =>
        {
            if (_actualizandoFiltros) return;
            // En búsqueda global el tipo limita la propia
            // búsqueda en CSDb (como en la TV): cambiarlo la
            // repite con ese tipo, no filtra en local.
            if (_busquedaGlobal)
            {
                string? tipo = TipoDelCombo();
                if (tipo != _tipoBusquedaGlobal)
                    await BuscarGlobalAsync();
            }
            else AplicarFiltros();
        };
        _comboGrupo.SelectionChanged += (_, _) => { if (!_actualizandoFiltros) AplicarFiltros(); };
        _comboMesFiltro.SelectionChanged += (_, _) => { if (!_actualizandoFiltros) AplicarFiltros(); };
        _lista.SelectionChanged += async (_, _) =>
        {
            if (_refrescandoLista) return;
            if (_lista.SelectedItem is Demo demo)
                await SeleccionarAsync(demo);
        };
        _lista.DoubleTapped += async (_, _) =>
        {
            if (_lista.SelectedItem is Demo demo)
                await LanzarAsync(demo, null);
        };
        _lista.KeyDown += async (_, e) =>
        {
            if (e.Key == Key.Enter && _lista.SelectedItem is Demo demo)
                await LanzarAsync(demo, null);
        };
    }

    // ---------- Fuente de datos ----------

    private void ActualizarBotonesFuente()
    {
        bool enLinea = _ajustes.Fuente == "enlinea";
        // La fuente activa se marca con la clase «activo» (fondo
        // de acento); los colores salen de los estilos para que
        // el texto no se vuelva negro al pulsar.
        _botonEnLinea.Classes.Set("activo", enLinea);
        _botonLocal.Classes.Set("activo", !enLinea);
        _comboMes.IsVisible = enLinea;
        _botonActualizar.IsVisible = enLinea;
        _botonBuscarGlobal.IsVisible = enLinea;
        _comboMesFiltro.IsVisible = !enLinea;
    }

    // Carga las demos según la fuente. En línea: primero la caché
    // del mes (instantáneo y sin red); si no hay o se fuerza, una
    // petición a CSDb. En local: escaneo de la carpeta.
    private async Task CargarFuenteAsync(bool forzarRed)
    {
        // Cargar mes o carpeta local sale de la búsqueda global.
        _busquedaGlobal = false;
        if (_ajustes.Fuente == "local")
        {
            if (_ajustes.CarpetaLocal.Length == 0 ||
                !Directory.Exists(_ajustes.CarpetaLocal))
            {
                _demos = new List<Demo>();
                RefrescarLista();
                MostrarDetalleVacio();
                Estado("Elige tu carpeta CSDB con el botón «Carpeta…» " +
                       "para navegar la colección local sin red.");
                return;
            }
            Estado("Escaneando " + _ajustes.CarpetaLocal + " …");
            string carpeta = _ajustes.CarpetaLocal;
            _demos = await Task.Run(() => ColeccionLocal.Escanear(carpeta));
            RefrescarLista();
            Estado(_demos.Count + " demos en la colección local (" +
                   ColeccionLocal.NormalizarRaiz(carpeta) + ").");
            SeleccionarDemoArranque();
            return;
        }

        // En línea.
        string mes = _ajustes.Mes;
        var cache = _cliente.CatalogoEnCache(mes);
        if (cache != null && !forzarRed)
        {
            _demos = cache.Value.Demos;
            RefrescarLista();
            Estado("Catálogo de " + Formato.NombreMes(mes) + " desde la caché " +
                   "(bajado el " + cache.Value.FechaDescarga + "). " +
                   "«Actualizar catálogo» lo vuelve a pedir a CSDb.");
            SeleccionarDemoArranque();
            return;
        }
        try
        {
            Estado("Pidiendo a CSDb el catálogo de " + Formato.NombreMes(mes) + " …");
            _demos = await _cliente.DescargarCatalogoAsync(mes);
            RefrescarLista();
            Estado(_demos.Count + " demos de " + Formato.NombreMes(mes) +
                   " en CSDb. Selecciona una para ver su ficha; " +
                   "doble clic la descarga y la lanza.");
            SeleccionarDemoArranque();
        }
        catch (CsdbException ex)
        {
            if (cache != null)
            {
                _demos = cache.Value.Demos;
                RefrescarLista();
            }
            EstadoError(ex.Message);
        }
    }

    // Tipo elegido en el combo, o null si es «Todos los tipos».
    private string? TipoDelCombo() =>
        _comboTipo.SelectedItem is string tipo &&
        ColeccionLocal.TiposDemo.Contains(tipo)
            ? tipo
            : null;

    // Búsqueda global en todo CSDb con el texto del buscador:
    // por nombre de demo y por grupo, dos peticiones prudentes
    // (ver ClienteCsdb.BuscarGlobalAsync). El tipo elegido en
    // el combo limita la búsqueda; «Todos los tipos» busca en
    // los cuatro tipos demo. La ficha y el lanzamiento de un
    // resultado son los mismos que desde el mes.
    private async Task BuscarGlobalAsync()
    {
        if (_ocupado || _ajustes.Fuente != "enlinea") return;
        string texto = (_buscador.Text ?? "").Trim();
        if (texto.Length < 2)
        {
            Estado("Escribe al menos 2 letras para buscar en todo CSDb.");
            return;
        }
        _ocupado = true;
        _botonBuscarGlobal.IsEnabled = false;
        try
        {
            string? tipo = TipoDelCombo();
            var resultado = await _cliente.BuscarGlobalAsync(
                texto, tipo, Estado);
            _busquedaGlobal = true;
            _textoBusquedaGlobal = texto;
            _tipoBusquedaGlobal = tipo;
            _demos = resultado.Demos;
            _seleccionada = null;
            RefrescarLista();
            int total = resultado.TotalPorNombre + resultado.TotalPorGrupo;
            Estado(_demos.Count + " demos para «" + texto +
                   "» en todo CSDb (" + resultado.TotalPorNombre +
                   " por nombre, " + resultado.TotalPorGrupo +
                   " por grupo)" +
                   (total > _demos.Count
                       ? "; se muestran las primeras 100 por vía, " +
                         "afina el texto o el tipo."
                       : ".") +
                   " Elige un mes para volver al catálogo del mes.");
            if (_demos.Count == 0) MostrarDetalleVacio();
        }
        catch (CsdbException ex)
        {
            EstadoError(ex.Message);
        }
        finally
        {
            _ocupado = false;
            _botonBuscarGlobal.IsEnabled = true;
        }
    }

    // Si se pidió una demo concreta al arrancar (--demo id), la marca.
    private void SeleccionarDemoArranque()
    {
        if (OpcionesArranque.DemoId == null) return;
        var demo = _demos.FirstOrDefault(d => d.IdCsdb == OpcionesArranque.DemoId);
        if (demo != null)
        {
            _lista.SelectedItem = demo;
            _lista.ScrollIntoView(demo);
        }
        OpcionesArranque.DemoId = null; // solo la primera vez
    }

    // ---------- Filtros y lista ----------

    private void RellenarMeses()
    {
        var meses = new List<string>();
        var fecha = new DateTime(DateTime.Now.Year, DateTime.Now.Month, 1);
        // CSDb archiva la escena desde 1982 (el año del C64), así
        // que el selector llega hasta enero de 1982: unos 540 meses.
        var limite = new DateTime(1982, 1, 1);
        while (fecha >= limite)
        {
            string mes = fecha.ToString("yyyy-MM");
            meses.Add(mes + " · " + Formato.NombreMes(mes));
            fecha = fecha.AddMonths(-1);
        }
        _actualizandoFiltros = true;
        _comboMes.ItemsSource = meses;
        _actualizandoFiltros = false;
    }

    private void SeleccionarMesEnCombo(string mes)
    {
        _actualizandoFiltros = true;
        if (_comboMes.ItemsSource is List<string> meses)
            _comboMes.SelectedItem = meses.FirstOrDefault(
                m => m.StartsWith(mes, StringComparison.Ordinal));
        _actualizandoFiltros = false;
    }

    private string? MesDelCombo() =>
        _comboMes.SelectedItem is string texto && texto.Length >= 7
            ? texto.Substring(0, 7)
            : null;

    // Reconstruye los combos de filtro desde las demos cargadas y
    // aplica los filtros a la lista.
    private void RefrescarLista()
    {
        _actualizandoFiltros = true;
        if (_busquedaGlobal)
        {
            // Los resultados llegan sin tipo ni grupo (los
            // rellena la ficha al seleccionar), así que el
            // combo de tipo ofrece los cuatro tipos demo para
            // poder repetir la búsqueda limitada a uno, y el
            // de grupo queda en «Todos los grupos».
            _comboTipo.ItemsSource = new List<string> { "Todos los tipos" }
                .Concat(ColeccionLocal.TiposDemo).ToList();
            _comboTipo.SelectedItem = _tipoBusquedaGlobal ?? "Todos los tipos";
            _comboGrupo.ItemsSource = new List<string> { "Todos los grupos" };
            _comboGrupo.SelectedIndex = 0;
        }
        else
        {
            _comboTipo.ItemsSource = new List<string> { "Todos los tipos" }
                .Concat(_demos.Select(d => d.Tipo).Distinct()
                    .OrderBy(t => t, StringComparer.OrdinalIgnoreCase)).ToList();
            _comboTipo.SelectedIndex = 0;
            _comboGrupo.ItemsSource = new List<string> { "Todos los grupos" }
                .Concat(_demos.Select(d => d.Grupo).Where(g => g.Length > 0)
                    .Distinct().OrderBy(g => g, StringComparer.OrdinalIgnoreCase)).ToList();
            _comboGrupo.SelectedIndex = 0;
        }
        _comboMesFiltro.ItemsSource = new List<string> { "Todos los meses" }
            .Concat(_demos.Select(d => d.Mes).Distinct()
                .OrderByDescending(m => m, StringComparer.Ordinal)).ToList();
        _comboMesFiltro.SelectedIndex = 0;
        _actualizandoFiltros = false;
        AplicarFiltros();
    }

    private void AplicarFiltros()
    {
        string busqueda = (_buscador.Text ?? "").Trim();
        string tipo = _comboTipo.SelectedItem as string ?? "Todos los tipos";
        string grupo = _comboGrupo.SelectedItem as string ?? "Todos los grupos";
        string mesFiltro = _comboMesFiltro.SelectedItem as string ?? "Todos los meses";

        // En búsqueda global la lista ya son los resultados de
        // CSDb: no se filtra en local ni por texto (un
        // resultado por grupo puede no llevarlo en el nombre)
        // ni por tipo/grupo (aún no se conocen sin ficha; el
        // tipo ya limitó la búsqueda en el servidor).
        var filtradas = _busquedaGlobal
            ? _demos.ToList()
            : _demos.Where(d =>
                (tipo == "Todos los tipos" || d.Tipo == tipo) &&
                (grupo == "Todos los grupos" || d.Grupo == grupo) &&
                (_ajustes.Fuente == "enlinea" ||
                 mesFiltro == "Todos los meses" || d.Mes == mesFiltro) &&
                (busqueda.Length == 0 ||
                 d.Nombre.Contains(busqueda, StringComparison.OrdinalIgnoreCase) ||
                 d.Grupo.Contains(busqueda, StringComparison.OrdinalIgnoreCase)))
                .ToList();

        _lista.ItemsSource = filtradas;
        _contador.Text = filtradas.Count + " de " + _demos.Count + " demos";
        if (filtradas.Count > 0 && _seleccionada == null)
            _lista.SelectedIndex = 0;
    }

    // Repinta las filas de la lista sin perder la selección:
    // la plantilla lee los textos al crear la fila, así que
    // cuando la ficha rellena grupo/fecha/tipo de un resultado
    // global hay que volver a asignar la fuente para verlo.
    private void RepintarFila(Demo demo)
    {
        var items = _lista.ItemsSource;
        if (items == null) return;
        _refrescandoLista = true;
        try
        {
            _lista.ItemsSource = null;
            _lista.ItemsSource = items;
            _lista.SelectedItem = demo;
        }
        finally
        {
            _refrescandoLista = false;
        }
    }

    // ---------- Ficha de la demo seleccionada ----------

    private async Task SeleccionarAsync(Demo demo)
    {
        _seleccionada = demo;
        // Si ya está en disco (caché o carpeta local), abrir los
        // comprimidos que quedaran pendientes (.d64.gz, .tar.gz…)
        // para que el detalle muestre el fichero lanzable.
        if (demo.Descargada && demo.CarpetaLocal != null &&
            Descompresor.DescomprimirPendientes(demo.CarpetaLocal).Count > 0)
            demo.Ficheros = ColeccionLocal.ListarFicheros(demo.CarpetaLocal);
        MostrarDetalle(demo);

        // En línea, la ficha se pide al seleccionar (caché primero).
        // Si falla la red, la ficha básica del catálogo sigue visible.
        if (_ajustes.Fuente == "enlinea" && !demo.FichaCargada)
        {
            try
            {
                Estado("Pidiendo la ficha de «" + demo.Nombre + "» a CSDb …");
                bool deRed = await _cliente.CargarFichaAsync(demo);
                if (_seleccionada != demo) return;
                // Con la ficha ya se saben mes y tipo: si ya
                // estaba descargada (típico en un resultado de
                // la búsqueda global), se marca «en disco» y su
                // fila se repinta con grupo, fecha y tipo.
                _cliente.MarcarSiDescargada(demo);
                RepintarFila(demo);
                MostrarDetalle(demo);
                Estado(deRed
                    ? "Ficha de «" + demo.Nombre + "» bajada de CSDb y cacheada."
                    : "Ficha de «" + demo.Nombre + "» desde la caché.");
            }
            catch (CsdbException ex)
            {
                if (_seleccionada == demo) EstadoError(ex.Message);
                return;
            }
        }

        // Captura de pantalla, si la ficha la trae.
        if (_ajustes.Fuente == "enlinea" && demo.UrlCaptura != null &&
            demo.RutaCaptura == null)
        {
            try
            {
                await _cliente.ObtenerCapturaAsync(demo);
                if (_seleccionada == demo) MostrarDetalle(demo);
            }
            catch (CsdbException)
            {
                // Sin captura no pasa nada: la ficha sigue completa.
            }
        }
    }

    private void MostrarDetalleVacio()
    {
        _detalle.Children.Clear();
        _detalle.Children.Add(new TextBlock
        {
            Text = "Selecciona una demo de la lista para ver su ficha.\n\n" +
                   "En línea: navegas el catálogo de CSDb por meses sin " +
                   "descargar nada; la demo se baja a la caché local solo " +
                   "cuando la lanzas (o con «Descargar sin lanzar»). Con " +
                   "«Buscar en todo CSDb» (o Enter en el buscador) buscas " +
                   "por nombre de demo y por grupo en todo CSDb, no solo " +
                   "en el mes.\n\n" +
                   "Carpeta local: apuntas la app a tu carpeta CSDB y " +
                   "navegas esa colección sin red.",
            Foreground = Secundario, TextWrapping = TextWrapping.Wrap,
            FontSize = 14, LineHeight = 21,
        });
    }

    private void MostrarDetalle(Demo demo)
    {
        _detalle.Children.Clear();

        // Captura de pantalla si ya está en caché.
        if (demo.RutaCaptura != null && File.Exists(demo.RutaCaptura))
        {
            try
            {
                using var flujo = File.OpenRead(demo.RutaCaptura);
                _detalle.Children.Add(new Image
                {
                    Source = new Bitmap(flujo),
                    Width = 384, Height = 272,
                    Stretch = Stretch.Uniform,
                    HorizontalAlignment = HorizontalAlignment.Left,
                });
            }
            catch
            {
                // Captura ilegible: se omite.
            }
        }

        _detalle.Children.Add(new TextBlock
        {
            Text = demo.Nombre, FontSize = 22,
            FontWeight = FontWeight.Bold, Foreground = Texto,
            TextWrapping = TextWrapping.Wrap,
        });
        if (demo.Grupo.Length > 0)
            _detalle.Children.Add(new TextBlock
            {
                Text = demo.Grupo, FontSize = 15, Foreground = Acento,
                TextWrapping = TextWrapping.Wrap,
            });
        _detalle.Children.Add(new TextBlock
        {
            // Sin huecos: un resultado global aún sin ficha no
            // trae tipo ni fecha, pero sí su coincidencia.
            Text = string.Join("  ·  ", new[]
            {
                demo.Tipo, demo.Fecha,
                demo.CoincidenciaBusqueda.Length > 0
                    ? "coincide por " + demo.CoincidenciaBusqueda : "",
                demo.IdCsdb.HasValue ? "CSDb #" + demo.IdCsdb.Value : "",
            }.Where(parte => parte.Length > 0)),
            Foreground = Secundario, FontSize = 13,
        });
        if (!string.IsNullOrEmpty(demo.Evento))
            _detalle.Children.Add(new TextBlock
            {
                Text = "Publicada en " + demo.Evento +
                       (!string.IsNullOrEmpty(demo.Puesto)
                           ? " · " + demo.Puesto : ""),
                Foreground = Secundario, FontSize = 13,
                TextWrapping = TextWrapping.Wrap,
            });
        if (demo.Creditos.Count > 0)
            _detalle.Children.Add(new TextBlock
            {
                Text = string.Join("   ·   ", demo.Creditos),
                Foreground = Secundario, FontSize = 12,
                TextWrapping = TextWrapping.Wrap,
            });

        // Botones de acción.
        var acciones = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 8,
            Margin = new Thickness(0, 6, 0, 2),
        };
        // Selector de destino: VICE en este ordenador o la
        // MiSTer por red. Se recuerda en los ajustes y el botón
        // verde dice siempre dónde va a lanzar.
        var textoLanzar = new TextBlock
        {
            Foreground = Brushes.White, FontWeight = FontWeight.SemiBold,
        };
        void ActualizarTextoLanzar() => textoLanzar.Text =
            _ajustes.DestinoLanzamiento == "mister"
                ? "▶  Lanzar en MiSTer"
                : "▶  Lanzar en VICE";
        ActualizarTextoLanzar();
        var comboDestino = new ComboBox
        {
            ItemsSource = new List<string> { "VICE", "MiSTer" },
            SelectedIndex = _ajustes.DestinoLanzamiento == "mister" ? 1 : 0,
            MinWidth = 110,
            VerticalAlignment = VerticalAlignment.Center,
        };
        comboDestino.SelectionChanged += (_, _) =>
        {
            _ajustes.DestinoLanzamiento =
                comboDestino.SelectedIndex == 1 ? "mister" : "vice";
            _ajustes.Guardar();
            ActualizarTextoLanzar();
            Estado(_ajustes.DestinoLanzamiento == "mister"
                ? "Destino: MiSTer" +
                  (_ajustes.MisterHost.Length > 0
                      ? " (" + _ajustes.MisterHost + ")."
                      : ". Configura su IP con el botón «MiSTer…».")
                : "Destino: VICE en este ordenador.");
        };
        acciones.Children.Add(comboDestino);

        var botonLanzar = new Button
        {
            Content = textoLanzar,
            Padding = new Thickness(14, 8),
        };
        botonLanzar.Classes.Add("lanzar"); // verde, texto siempre blanco
        botonLanzar.Click += async (_, _) => await LanzarAsync(demo, null);
        acciones.Children.Add(botonLanzar);

        if (_ajustes.Fuente == "enlinea" && !demo.Descargada)
        {
            var botonDescargar = new Button
            {
                Content = "Descargar sin lanzar",
                Padding = new Thickness(12, 8),
            };
            botonDescargar.Click += async (_, _) => await DescargarAsync(demo);
            acciones.Children.Add(botonDescargar);
        }
        if (demo.Url.Length > 0)
        {
            var botonFicha = new Button
            {
                Content = "Ficha en CSDb ↗", Padding = new Thickness(12, 8),
            };
            botonFicha.Click += (_, _) => AbrirEnNavegador(demo.Url);
            acciones.Children.Add(botonFicha);
        }
        _detalle.Children.Add(acciones);

        // Estado en disco y ficheros / enlaces.
        if (demo.Descargada)
        {
            var principal = demo.FicheroPrincipal;
            _detalle.Children.Add(new TextBlock
            {
                Text = "En disco: " + demo.CarpetaLocal +
                       (principal != null
                           ? "\nAl lanzar se abre: " + principal.RutaRelativa
                           : "\nSin fichero lanzable en VICE."),
                Foreground = Secundario, FontSize = 12,
                TextWrapping = TextWrapping.Wrap,
            });
            _detalle.Children.Add(TituloSeccion(
                "Ficheros (doble clic en uno lanzable lo lanza en el destino elegido)"));
            var listaFicheros = new ListBox
            {
                ItemsSource = demo.Ficheros,
                MaxHeight = 260,
                ItemTemplate = new FuncDataTemplate<FicheroDemo>((f, _) =>
                    TextoReciclable(f, x => x.TextoLista,
                        x => x.EsLanzable ? Texto : Secundario)),
            };
            listaFicheros.DoubleTapped += async (_, _) =>
            {
                if (listaFicheros.SelectedItem is FicheroDemo fichero)
                {
                    if (fichero.EsLanzable ||
                        Descompresor.EsComprimido(fichero.RutaRelativa))
                        await LanzarAsync(demo, fichero);
                    else Estado("«" + fichero.RutaRelativa +
                                "» no es un formato lanzable directamente.");
                }
            };
            _detalle.Children.Add(listaFicheros);
        }
        else if (demo.Enlaces.Count > 0)
        {
            _detalle.Children.Add(new TextBlock
            {
                Text = "Aún no está descargada: se bajará a la caché al lanzarla.",
                Foreground = Secundario, FontSize = 12,
            });
            _detalle.Children.Add(TituloSeccion("Descargas en su ficha de CSDb"));
            var listaEnlaces = new ListBox
            {
                ItemsSource = demo.Enlaces,
                MaxHeight = 220,
                ItemTemplate = new FuncDataTemplate<EnlaceDescarga>((e, _) =>
                    TextoReciclable(e,
                        x => (x.EsInterno ? "↓ " : "↗ ") + x.TextoLista,
                        x => x.EsInterno ? Texto : Secundario)),
            };
            listaEnlaces.DoubleTapped += (_, _) =>
            {
                if (listaEnlaces.SelectedItem is EnlaceDescarga enlace &&
                    !enlace.EsInterno)
                    AbrirEnNavegador(enlace.Url);
            };
            _detalle.Children.Add(listaEnlaces);
        }
        else if (_ajustes.Fuente == "enlinea")
        {
            _detalle.Children.Add(new TextBlock
            {
                Text = demo.FichaCargada
                    ? "Su ficha no trae descargas internas en CSDb."
                    : "Cargando su ficha…",
                Foreground = Secundario, FontSize = 12,
            });
        }
    }

    // Texto de una fila de lista (ficheros/enlaces) a prueba de
    // reciclado de plantillas: Avalonia puede crear el control
    // con el dato a null y reutilizarlo luego para el dato de
    // verdad sin volver a llamar a la plantilla, y la fila
    // quedaba vacía (visto en captura con la ficha en caché,
    // que se pinta todo de golpe). Actualizar también al
    // cambiar el DataContext lo deja siempre con su texto.
    private static TextBlock TextoReciclable<T>(
        T? inicial, Func<T, string> texto, Func<T, IBrush> color)
        where T : class
    {
        var bloque = new TextBlock { FontSize = 13 };
        void Actualizar(object? dato)
        {
            if (dato is T valor)
            {
                bloque.Text = texto(valor);
                bloque.Foreground = color(valor);
            }
        }
        Actualizar(inicial);
        bloque.DataContextChanged += (_, _) =>
            Actualizar(bloque.DataContext);
        return bloque;
    }

    private static TextBlock TituloSeccion(string texto) => new TextBlock
    {
        Text = texto, FontSize = 13, FontWeight = FontWeight.SemiBold,
        Foreground = Texto, Margin = new Thickness(0, 8, 0, 0),
    };

    // ---------- Descargar y lanzar ----------

    private async Task DescargarAsync(Demo demo)
    {
        if (_ocupado) return;
        _ocupado = true;
        try
        {
            await _cliente.DescargarDemoAsync(demo, Estado);
            if (_seleccionada == demo) MostrarDetalle(demo);
            _lista.ItemsSource = _lista.ItemsSource; // refresca «en disco»
        }
        catch (CsdbException ex)
        {
            EstadoError(ex.Message);
        }
        finally
        {
            _ocupado = false;
        }
    }

    // Lanza la demo en el destino elegido (VICE o MiSTer): si
    // viene del catálogo y no está en la caché, primero la
    // descarga. fichero concreto o el principal.
    private async Task LanzarAsync(Demo demo, FicheroDemo? fichero)
    {
        if (_ocupado) return;
        _ocupado = true;
        try
        {
            if (!demo.Descargada)
            {
                if (_ajustes.Fuente == "local")
                {
                    EstadoError("«" + demo.Nombre + "» no tiene ficheros en la carpeta local.");
                    return;
                }
                await _cliente.DescargarDemoAsync(demo, Estado);
                if (_seleccionada == demo) MostrarDetalle(demo);
            }

            // Última pasada de descompresión por si la demo venía
            // de la carpeta local con un .gz/.tar.gz sin abrir.
            if (demo.CarpetaLocal != null &&
                Descompresor.DescomprimirPendientes(demo.CarpetaLocal).Count > 0)
            {
                demo.Ficheros = ColeccionLocal.ListarFicheros(demo.CarpetaLocal);
                if (fichero != null && !fichero.EsLanzable &&
                    Descompresor.EsComprimido(fichero.RutaRelativa))
                    fichero = null; // era el comprimido: usar el principal
                if (_seleccionada == demo) MostrarDetalle(demo);
            }

            fichero ??= demo.FicheroPrincipal;
            if (fichero == null)
            {
                EstadoError("«" + demo.Nombre +
                            "» no trae ningún fichero lanzable " +
                            "(.prg, .d64, .crt, .tap…).");
                return;
            }

            bool enMister = _ajustes.DestinoLanzamiento == "mister";
            if (enMister && _ajustes.MisterHost.Trim().Length == 0)
            {
                // Primera vez: pedir IP/usuario/contraseña en el
                // diálogo antes de intentar nada por red.
                Estado("Configura la MiSTer para poder lanzar en ella.");
                await MostrarDialogoMisterAsync();
                if (_ajustes.MisterHost.Trim().Length == 0) return;
            }

            ILanzador lanzador = enMister
                ? _lanzadorMister
                : _lanzadorVice;
            string? error = await lanzador.LanzarAsync(demo, fichero, Estado);
            if (error != null)
            {
                EstadoError(error);
                return;
            }
            if (enMister)
            {
                // Honestidad sobre el arranque: .prg/.crt arrancan
                // solos; disco/cinta quedan montados y hay que
                // cargar a mano en el C64 de la MiSTer.
                Estado(MisterLanzador.ArrancaSolo(fichero.RutaRelativa)
                    ? "Lanzada «" + demo.Nombre + "» en la MiSTer (" +
                      _ajustes.MisterHost.Trim() + "): " +
                      fichero.RutaRelativa
                    : "«" + demo.Nombre + "» está en la MiSTer (" +
                      _ajustes.MisterHost.Trim() + ") con " +
                      fichero.RutaRelativa + " montado. El C64 no " +
                      "autoarranca discos/cintas: teclea " +
                      "LOAD\"*\",8,1 y RUN (o Shift+Esc con JiffyDOS).");
            }
            else
            {
                string vice = _lanzadorVice.RutaVice ?? "x64sc";
                Estado("Lanzada «" + demo.Nombre + "» en VICE: " +
                       ViceLanzador.ComandoTexto(vice, fichero.RutaCompleta));
            }
        }
        catch (CsdbException ex)
        {
            EstadoError(ex.Message);
        }
        finally
        {
            _ocupado = false;
        }
    }

    private void AbrirEnNavegador(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            EstadoError("No pude abrir el navegador: " + ex.Message);
        }
    }

    // ---------- Selectores y menús ----------

    private async Task ElegirCarpetaLocalAsync()
    {
        var carpetas = await StorageProvider.OpenFolderPickerAsync(
            new FolderPickerOpenOptions
            {
                Title = "Elige tu carpeta CSDB (la que contiene 2026-11, 2026-10…)",
                AllowMultiple = false,
            });
        if (carpetas.Count == 0) return;
        _ajustes.CarpetaLocal = carpetas[0].Path.LocalPath;
        _ajustes.Fuente = "local";
        _ajustes.Guardar();
        ActualizarBotonesFuente();
        await CargarFuenteAsync(forzarRed: false);
    }

    private void MostrarMenuCache(Button boton)
    {
        var menu = new MenuFlyout();
        var elegir = new MenuItem
        {
            Header = "Elegir carpeta caché… (ahora: " + _ajustes.CacheEfectiva + ")",
        };
        elegir.Click += async (_, _) =>
        {
            var carpetas = await StorageProvider.OpenFolderPickerAsync(
                new FolderPickerOpenOptions
                {
                    Title = "Carpeta caché para las demos descargadas",
                    AllowMultiple = false,
                });
            if (carpetas.Count == 0) return;
            _ajustes.CarpetaCache = carpetas[0].Path.LocalPath;
            _ajustes.Guardar();
            Estado("Caché de descargas en " + _ajustes.CacheEfectiva +
                   ". Las demos ya bajadas a la anterior no se mueven.");
            await CargarFuenteAsync(forzarRed: false);
        };
        var porDefecto = new MenuItem { Header = "Usar la caché por defecto" };
        porDefecto.Click += async (_, _) =>
        {
            _ajustes.CarpetaCache = "";
            _ajustes.Guardar();
            Estado("Caché de descargas en " + _ajustes.CacheEfectiva + ".");
            await CargarFuenteAsync(forzarRed: false);
        };
        menu.Items.Add(elegir);
        menu.Items.Add(porDefecto);
        menu.ShowAt(boton);
    }


    // Diálogo de conexión a la MiSTer: IP, puerto, usuario y
    // contraseña SSH, y ruta del core C64. La contraseña se
    // escribe oculta y se guarda cifrada en el ajustes.json
    // local (clave separada, ver CifradoContrasena.cs); nunca
    // se muestra en claro al reabrir (el campo va con puntos)
    // ni sale en mensajes.
    private async Task MostrarDialogoMisterAsync()
    {
        var campoHost = new TextBox
        {
            Text = _ajustes.MisterHost,
            Watermark = "IP o nombre, p. ej. 192.168.1.50",
        };
        var campoPuerto = new TextBox
        {
            Text = _ajustes.MisterPuerto.ToString(),
            Watermark = "22",
        };
        var campoUsuario = new TextBox
        {
            Text = _ajustes.MisterUsuario,
            Watermark = "root",
        };
        var campoContrasena = new TextBox
        {
            Text = _ajustes.MisterContrasena,
            PasswordChar = '•',
            Watermark = "Contraseña SSH de la MiSTer",
        };
        var campoCore = new TextBox
        {
            Text = _ajustes.MisterCoreC64,
            Watermark = "_Computer/C64",
        };
        var mensaje = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap, FontSize = 12,
            Foreground = Secundario,
            Text = _ajustes.MisterContrasenaError ??
                   "La MiSTer trae SSH de serie. Si no cambiaste " +
                   "nada, el usuario es root y la contraseña es la " +
                   "de fábrica que documenta MiSTer. La contraseña " +
                   "se guarda cifrada en tu ajustes.json local, " +
                   "con la clave en un fichero separado.",
        };

        // Lee los campos a los ajustes (sin guardar aún) y
        // devuelve el error de validación, si lo hay.
        string? LeerCampos()
        {
            _ajustes.MisterHost = (campoHost.Text ?? "").Trim();
            _ajustes.MisterUsuario = (campoUsuario.Text ?? "").Trim();
            _ajustes.MisterContrasena = campoContrasena.Text ?? "";
            _ajustes.MisterCoreC64 = (campoCore.Text ?? "").Trim();
            if (!int.TryParse((campoPuerto.Text ?? "").Trim(),
                              out int puerto))
                return "El puerto debe ser un número (el normal es 22).";
            _ajustes.MisterPuerto = puerto;
            return MisterLanzador.Validar(_ajustes);
        }

        var dialogo = new Window
        {
            Title = "MiSTer — conexión por red",
            Width = 460, Height = 520,
            MinWidth = 420, MinHeight = 480,
            Background = Fondo,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
        };

        var botonProbar = new Button { Content = "Probar conexión" };
        botonProbar.Click += async (_, _) =>
        {
            string? error = LeerCampos();
            if (error != null)
            {
                mensaje.Text = error;
                mensaje.Foreground = Rojo;
                return;
            }
            botonProbar.IsEnabled = false;
            mensaje.Text = "Conectando con " + _ajustes.MisterHost + "…";
            mensaje.Foreground = Secundario;
            var (errorConexion, mensajeOk) =
                await _lanzadorMister.ProbarConexionAsync();
            botonProbar.IsEnabled = true;
            mensaje.Text = errorConexion ?? mensajeOk ?? "";
            mensaje.Foreground = errorConexion != null ? Rojo : Verde;
            if (errorConexion == null) _ajustes.Guardar();
        };

        var botonGuardar = new Button
        {
            Content = new TextBlock
            {
                Text = "Guardar", Foreground = Brushes.White,
                FontWeight = FontWeight.SemiBold,
            },
            Padding = new Thickness(16, 7),
        };
        botonGuardar.Classes.Add("lanzar");
        botonGuardar.Click += (_, _) =>
        {
            string? error = LeerCampos();
            if (error != null)
            {
                mensaje.Text = error;
                mensaje.Foreground = Rojo;
                return;
            }
            if (!_ajustes.Guardar())
            {
                mensaje.Text = _ajustes.MisterContrasenaError ??
                    "No pude guardar los ajustes (¿carpeta de " +
                    "solo lectura?).";
                mensaje.Foreground = Rojo;
                return;
            }
            Estado("Datos de la MiSTer guardados (" +
                   _ajustes.MisterHost + "). Elige destino MiSTer " +
                   "junto al botón de lanzar.");
            dialogo.Close();
        };

        var botonCancelar = new Button { Content = "Cancelar" };
        botonCancelar.Click += (_, _) => dialogo.Close();

        // La huella SSH se fija en la primera conexión; borrarla
        // es la salida si se reinstala la MiSTer o cambia la SD.
        var botonHuella = new Button
        {
            Content = _ajustes.MisterHuellaHost.Length > 0
                ? "Borrar huella SSH guardada"
                : "Huella SSH: se fijará en la primera conexión",
            IsEnabled = _ajustes.MisterHuellaHost.Length > 0,
        };
        botonHuella.Click += (_, _) =>
        {
            _ajustes.MisterHuellaHost = "";
            _ajustes.Guardar();
            botonHuella.Content =
                "Huella SSH: se fijará en la primera conexión";
            botonHuella.IsEnabled = false;
            mensaje.Text = "Huella borrada. La próxima conexión " +
                           "fijará la nueva.";
            mensaje.Foreground = Secundario;
        };

        TextBlock Etiqueta(string texto) => new TextBlock
        {
            Text = texto, FontSize = 13,
            FontWeight = FontWeight.SemiBold, Foreground = Texto,
        };

        var panel = new StackPanel { Spacing = 7, Margin = new Thickness(18) };
        panel.Children.Add(new TextBlock
        {
            Text = "Lanzar demos en la MiSTer", FontSize = 18,
            FontWeight = FontWeight.Bold, Foreground = Texto,
        });
        panel.Children.Add(Etiqueta("IP o nombre de la MiSTer"));
        panel.Children.Add(campoHost);
        panel.Children.Add(Etiqueta("Puerto SSH"));
        panel.Children.Add(campoPuerto);
        panel.Children.Add(Etiqueta("Usuario"));
        panel.Children.Add(campoUsuario);
        panel.Children.Add(Etiqueta("Contraseña"));
        panel.Children.Add(campoContrasena);
        panel.Children.Add(Etiqueta("Core C64 en la SD (sin extensión)"));
        panel.Children.Add(campoCore);
        panel.Children.Add(mensaje);
        panel.Children.Add(botonHuella);
        var botones = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 8, 0, 0),
        };
        botones.Children.Add(botonProbar);
        botones.Children.Add(botonCancelar);
        botones.Children.Add(botonGuardar);
        panel.Children.Add(botones);
        dialogo.Content = new ScrollViewer { Content = panel };
        await dialogo.ShowDialog(this);
    }

    private void MostrarMenuVice(Button boton)
    {
        string? detectado = _lanzadorVice.RutaVice;
        var menu = new MenuFlyout();
        var elegir = new MenuItem
        {
            Header = "Elegir ruta de VICE (x64sc)…",
        };
        elegir.Click += async (_, _) =>
        {
            var ficheros = await StorageProvider.OpenFilePickerAsync(
                new FilePickerOpenOptions
                {
                    Title = "Elige el ejecutable x64sc de VICE",
                    AllowMultiple = false,
                });
            if (ficheros.Count == 0) return;
            _ajustes.RutaVice = ficheros[0].Path.LocalPath;
            _ajustes.Guardar();
            // Confirmar al momento si de esa ruta sale un VICE
            // usable (en macOS se elige el paquete x64sc.app y el
            // ejecutable va dentro), para no descubrirlo al lanzar.
            string? resuelto = _lanzadorVice.RutaVice;
            Estado(resuelto != null
                ? "VICE manual: " + resuelto
                : "Ojo: en «" + _ajustes.RutaVice +
                  "» no hay ningún x64sc ejecutable. Elige el " +
                  "ejecutable x64sc o su paquete x64sc.app.");
        };
        var automatico = new MenuItem
        {
            Header = "Usar autodetección" +
                     (detectado != null ? " (ahora: " + detectado + ")" : " (no encontrado)"),
        };
        automatico.Click += (_, _) =>
        {
            _ajustes.RutaVice = "";
            _ajustes.Guardar();
            string? ruta = _lanzadorVice.RutaVice;
            Estado(ruta != null
                ? "VICE autodetectado: " + ruta
                : "VICE no encontrado en el PATH ni en las rutas típicas. " +
                  "Indica su ruta con «VICE…».");
        };
        menu.Items.Add(elegir);
        menu.Items.Add(automatico);
        menu.ShowAt(boton);
    }

    // ---------- Barra de estado ----------

    // OJO: los avisos de progreso pueden venir de un hilo de fondo
    // (el lanzamiento en MiSTer corre en Task.Run para no congelar
    // la ventana mientras habla por SSH/SFTP). Avalonia solo deja
    // tocar la interfaz desde su hilo: sin este salto, el primer
    // aviso de progreso lanzaba «Call from invalid thread» y el
    // lanzamiento moría antes de conectar (visto el 2026-12-29).
    private void Estado(string mensaje)
    {
        if (!Dispatcher.UIThread.CheckAccess())
        {
            Dispatcher.UIThread.Post(() => Estado(mensaje));
            return;
        }
        _estado.Text = mensaje;
        _estado.Foreground = Texto;
    }

    private void EstadoError(string mensaje)
    {
        if (!Dispatcher.UIThread.CheckAccess())
        {
            Dispatcher.UIThread.Post(() => EstadoError(mensaje));
            return;
        }
        _estado.Text = mensaje;
        _estado.Foreground = Rojo;
    }
}
