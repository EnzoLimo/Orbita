using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;

namespace Orbita;

internal partial class MainWindow
{
    private Brush Brush(string key)=>(Brush)FindResource(key);
    private void ApplyColors()
    {
        var light=Options.Light;
        var colors=new Dictionary<string,(string Dark,string Light)>{
            ["Base"]=("#0B0E13","#F8FAFC"), ["Side"]=("#171B20","#EBF0F4"),["Surface"]=("#131820","#FFFFFF"),
            ["Hover"]=("#2B333C","#DEE6EC"),["Ink"]=("#F4F6FA","#152631"),["Muted"]=("#ABB6C5","#4F6270"),
            ["Line"]=("#303741","#CFD8DE"),["Teal"]=("#8BEED4","#086756"),["Active"]=("#203B39","#CCF0E7"),
            ["Error"]=("#FFA89B","#A82923")
        };
        foreach(var pair in colors)Resources[pair.Key]=OrbitGlyph.ColorBrush(light?pair.Value.Light:pair.Value.Dark);
        if(SystemParameters.HighContrast)
        {
            foreach(var key in new[]{"Base","Side","Surface","Hover","Active"})Resources[key]=SystemColors.WindowBrush;
            foreach(var key in new[]{"Ink","Muted","Line","Error"})Resources[key]=SystemColors.WindowTextBrush;
            Resources["Teal"]=SystemColors.HotTrackBrush;
        }
        Resources["Spectrum"]=SystemParameters.HighContrast?SystemColors.WindowTextBrush:
            new LinearGradientBrush(OrbitGlyph.ColorOf(light?"#007463":"#88F5D8"),OrbitGlyph.ColorOf(light?"#5239AA":"#B29EFF"),6)
            {GradientStops={new GradientStop(OrbitGlyph.ColorOf(light?"#286AB3":"#89C9FA"),.53)}};
        Resources["Selection"]=SystemParameters.HighContrast?SystemColors.WindowBrush:GlassLens.Texture(188,38,19,light,true);
        Resources["TutorialSurface"]=SystemParameters.HighContrast||light?Brush("Surface"):
            new LinearGradientBrush(OrbitGlyph.ColorOf("#20313D"),OrbitGlyph.ColorOf("#121D26"),60);
        Brush Glass(string a,string b,string fallback)
        {
            if(SystemParameters.HighContrast)return Brush(fallback);
            var fill=new LinearGradientBrush(OrbitGlyph.ColorOf(a),OrbitGlyph.ColorOf(b),new Point(0,0),new Point(1,.7));
            fill.Freeze();return fill;
        }
        Resources["Sheet"]=light?Glass("#FFFFFF","#F2F7FB","Surface"):Glass("#1D252F","#151A23","Surface");
        Resources["Rim"]=light?Glass("#AEC9CC","#CCD7E3","Line"):Glass("#425160","#303847","Line");
        Resources["Inset"]=light?Glass("#EEF5FA","#E3EBF5","Surface"):Glass("#2D3743","#1F2631","Surface");
        Resources["SectionHead"]=light?Glass("#D5F7F0","#EBE8FF","Surface"):Glass("#143533","#202039","Surface");
        Resources["ActionFill"]=Glass("#96F9DF","#5FE4D2","Surface");
        Resources["ActionInk"]=SystemParameters.HighContrast?SystemColors.WindowTextBrush:OrbitGlyph.ColorBrush("#102924");
        Rail.InvalidateVisual();ModeLens.InvalidateVisual();DestinationLens.InvalidateVisual();
        Orb.Light=light;
        Orb.InvalidateVisual();
    }
    private TextBlock Label(string label,double size=14,string color="Ink",bool bold=false)
        => new() {Text=label,FontSize=size,Foreground=Brush(color),FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center};
    private StackPanel IconLabel(string glyph,string title)
    {
        var item=new StackPanel {Orientation=Orientation.Horizontal};
        item.Children.Add(new TextBlock {Text=glyph,FontSize=16,FontFamily=icons,Margin=new Thickness(0,2,10,0),VerticalAlignment=VerticalAlignment.Center});
        item.Children.Add(new TextBlock {Text=title,VerticalAlignment=VerticalAlignment.Center});
        return item;
    }
    private Button Btn(string title,Action action,string? style=null)
    {
        var btn=new Button {Content=title,VerticalAlignment=VerticalAlignment.Center};
        if(style!=null)btn.Style=(Style)FindResource(style);
        AutomationProperties.SetName(btn,title);
        btn.Click+=(_,_)=>action();
        return btn;
    }
    private readonly DockPanel NavCategory=new();
    private void BuildNav()
    {
        Navigation.Children.Clear();
        BottomNav.Children.Clear();
        menus.Clear();
        void Add(string name,string glyph,bool bottom=false)
        {
            var btn=Btn(name,()=>ShowPage(name),"Ghost");
            btn.Tag="LensButton";
            btn.Content=IconLabel(glyph,name);
            btn.HorizontalContentAlignment=HorizontalAlignment.Left;
            btn.Margin=new Thickness(0,1,0,2);
            btn.Padding=new Thickness(11,9,8,9);
            (bottom?BottomNav:Navigation).Children.Add(btn);
            menus[name]=btn;
        }
        Add("Asistente","\uE8BD");
        Add("Historial","\uE81C");
        Add("Actividad","\uE9D2");
        Add("Recordatorios","\uEA8F");
        Add("Espacio local","\uE8F1");
        var category=Label("PERSONALIZAR",11,"Muted",true);
        NavCategory.Children.Clear();
        NavCategory.Margin=new Thickness(12,25,0,10);
        NavCategory.Children.Add(category);
        NavCategory.Children.Add(new Border{Height=1,VerticalAlignment=VerticalAlignment.Center,Background=Brush("Line"),Margin=new(10,0,7,0)});
        Navigation.Children.Add(NavCategory);
        Add("ChatGPT","\uE77B");
        Add("Modelos","\uF158");
        Add("Agente","\uE945");
        Add("Conexiones","\uE71B");
        Add("Ajustes","\uE713",true);
    }

    private void BuildModes()
    {
        Modes.Children.Clear();
        switches.Clear();
        string[] glyphs=["\uE945","\uE720","\uE7F4","\uE707"];
        foreach(Mode m in Enum.GetValues<Mode>())
        {
            var b=Btn(labels[(int)m],()=>SetMode(m),"Ghost");
            b.Tag="LensButton";
            b.Content=IconLabel(glyphs[(int)m],labels[(int)m]);
            b.Padding=new Thickness(12,7,12,7);
            b.Margin=new Thickness(2,0,2,0);
            if(m!=Mode.Dictate)Modes.Children.Add(b);
            switches[m]=b;
        }
    }

    private void SetMode(Mode chosen)
    {
        if(chosen!=mode){Motion.Changed(Greeting);Motion.Changed(Subtitle);Motion.Enter(Suggestions,y:8);}
        mode=chosen;
        TeamTools.Visibility=chosen==Mode.Agent?Visibility.Visible:Visibility.Collapsed;
        TeamLabel();
        foreach(var (id,b) in switches)
        {
            b.Background=id==mode?Brush("Teal"):Brushes.Transparent;
            b.Foreground=Brush(id==mode?"Base":"Muted");
        }
        SetGreeting();
        Subtitle.Text=mode switch {
            Mode.Dictate=>"Usa el atajo en otra app para dictar directamente en su campo de texto.",
            Mode.Look=>"Consulta la ventana de destino o adjunta un recorte.",
            Mode.Guide=>"Te señalo el control en la ventana y tú decides cuándo pulsarlo.",
            _=>"Elige un modelo o deja que Órbita lo elija según tu tarea." };
        Placeholder.Text=mode switch { Mode.Dictate=>"Dicta o pega aquí el texto que quieras corregir…",Mode.Look=>"Pregunta sobre la ventana o el archivo…",
            Mode.Guide=>"Indica un botón, un ajuste o una herramienta…",_=>"Pregunta o escribe una orden…" };
        UpdateShortcuts();
        Suggestions.Children.Clear();
        void Suggest(string name,string query,Mode? alternative=null)
        {
            if(Suggestions.Children.Count>=3)return;
            var btn=Btn(name,()=>{
                if(alternative.HasValue)SetMode(alternative.Value);
                ComposerText.Text=query;
                ComposerText.CaretIndex=query.Length;
                ComposerText.Focus();
            },"Ghost");
            int slot=Suggestions.Children.Count;
            string[] marks=["\uE7F4","\uE790","\uEA8F"];
            var content=IconLabel(marks[slot],name);
            var symbol=(TextBlock)content.Children[0];
            content.Children.RemoveAt(0);
            symbol.Margin=new Thickness(0);
            symbol.HorizontalAlignment=HorizontalAlignment.Center;
            var accent=Options.Light||SystemParameters.HighContrast?Brush("Teal"):OrbitGlyph.ColorBrush(new[]{"#85EFDB","#87D9FF","#B29AFF"}[slot]);
            symbol.Foreground=accent;
            var badge=new Border{CornerRadius=new CornerRadius(17),Width=31,Height=31,
                Background=Options.Light||SystemParameters.HighContrast?Brush("Active"):OrbitGlyph.ColorBrush(new[]{"#173132","#192E40","#25243E"}[slot]),Child=symbol,Margin=new Thickness(0,0,10,0)};
            content.Children.Insert(0,badge);
            btn.Content=new Viewbox{Child=content,StretchDirection=StretchDirection.DownOnly};
            btn.Tag="Suggestion";
            btn.FontSize=Shell.ActualWidth>=1150?17:13;
            btn.Foreground=Brush("Ink");
            btn.Background=Brush("Sheet");
            btn.BorderThickness=new Thickness(1);
            btn.Padding=new Thickness(13,4,10,4);
            btn.VerticalAlignment=VerticalAlignment.Stretch;
            btn.HorizontalContentAlignment=HorizontalAlignment.Left;
            btn.Margin=new Thickness(6,0,6,0);
            Suggestions.Children.Add(btn);
        }
        if(offerLocalTask&&mode==Options.Personal.InitialMode&&!HasModel)
            Suggest("Mis pendientes","Abre Espacio local y crea una lista llamada Mis pendientes.",Mode.Agent);
        switch(mode)
        {
            case Mode.Agent:
                foreach(var topic in Options.Personal.Suggestions())Suggest(topic.Label,topic.Prompt);
                Suggest("Resumir pantalla","Resume lo que ves en esta pantalla.",Mode.Look);
                Suggest("Corregir selección","Corrige la ortografía del texto seleccionado.");
                Suggest("Crear recordatorio","Recuérdame en 15 minutos ");
                break;
            case Mode.Guide: Suggest("Configuración","¿Dónde encuentro Configuración?");Suggest("Buscar","Buscar");Suggest("Guardar como","Guardar como");break;
            case Mode.Look: Suggest("Explicar","Explica el contenido de esta ventana.");Suggest("Extraer texto","Extrae el texto visible.");Suggest("Resumir","Resume los puntos clave.");break;
            default:
                Suggestions.Children.Add(Btn("Configurar idioma y estilo",()=>ShowPage("Dictado"),"Ghost"));
                Suggestions.Children.Add(Btn("Configurar atajos",()=>ShowPage("Ajustes"),"Ghost"));break;
        }
    }
    private void UpdateShortcuts()
    {
        string key=mode==Mode.Dictate?"Dictado":"Voz";
        MicShortcut.Text=mode is Mode.Look or Mode.Guide?"":Options.Keys.GetValueOrDefault(key,"").Replace("+"," + ");
    }
    internal void ShowPage(string name)
    {
        if(approval!=null)return;
        if(name!="Asistente"&&TutorialActive)EndTutorial(false);
        string previousPage=section;
        section=PageName.Text=name;
        foreach(var (title,b) in menus)
        {
            b.Background=name==title?Brush("Selection"):Brushes.Transparent;
            b.Foreground=Brush(name==title?"Teal":"Muted");
            b.FontWeight=name==title?FontWeights.SemiBold:FontWeights.Normal;
        }
        bool home=name=="Asistente";
        DestinationLens.Visibility=Home.Visibility=FloatButton.Visibility=home?Visibility.Visible:Visibility.Collapsed;
        ToolsSlot.Child=null;
        if(previousPage!=name)advancedPage=null;
        PageScroll.Visibility=home?Visibility.Collapsed:Visibility.Visible;
        Page.Children.Clear();
        PageScroll.ScrollToTop();
        if(previousPage!=name&&IsVisible)
        {
            var order=menus.Keys.ToList();
            var direction=order.IndexOf(name)<order.IndexOf(previousPage)?-1:1;
            Motion.Enter(home?Home:PageScroll,x:direction*8);
            Motion.Changed(PageName);
        }
        if(home)return;
        if(advancedPage!=null){LegacyPage(advancedPage);return;}
        switch(name)
        {
            case "ChatGPT":AccountDashboard();break;
            case "Modelos":ModelsDashboard();break;
            case "Historial":HistoryDashboard();break;
            case "Actividad":StatsDashboard();break;
            case "Agente":AgentDashboard();break;
            case "Recordatorios":AlarmDashboard();break;
            case "Conexiones":ConnectionsDashboard();break;
            case "Espacio local":WorkspaceDashboard();break;
            case "Ajustes":SettingsDashboard();break;
            case "Dictado":DictationPage();break;
        }
    }
    private void Heading(string title,string subtitle="")
    {
        bool first=Page.Children.Count==0;
        var h=Label(title,first?25:18,"Ink",true);
        h.FontWeight=FontWeights.Bold;
        var text=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
        text.Children.Add(h);
        if(subtitle.Length>0)
        {
            var sub=Label(subtitle,13,"Muted");
            sub.Margin=new Thickness(0,5,0,0);sub.LineHeight=19;
            text.Children.Add(sub);
        }
        var group=new DockPanel();
        if(first&&menus.TryGetValue(section,out var item)&&item.Content is StackPanel icon)
        {
            var mark=Label(((TextBlock)icon.Children[0]).Text,24,"Teal");
            mark.FontFamily=icons;mark.HorizontalAlignment=HorizontalAlignment.Center;
            group.Children.Add(new Border{Child=mark,Background=Brush("Surface"),BorderBrush=Brush("Rim"),
                BorderThickness=new(1),CornerRadius=new(17),Width=52,Height=52,Margin=new(0,0,16,0)});
        }
        else group.Children.Add(new Border{Width=4,Height=20,CornerRadius=new(2),Background=Brush("Spectrum"),Margin=new(0,3,11,0),VerticalAlignment=VerticalAlignment.Top});
        group.Children.Add(text);
        if(first)
        {
            var header=Card(group);
            header.Background=Brush("SectionHead");header.Padding=new(21,18,21,18);
            header.Margin=new(0,0,0,18);header.CornerRadius=new(22);
        }
        else {group.Margin=new(3,18,3,12);Page.Children.Add(group);}
    }
    private Border Card(UIElement contents,Panel? host=null)
    {
        var border=new Border {Child=contents,Background=Brush("Sheet"),CornerRadius=new CornerRadius(17),
            BorderBrush=Brush("Rim"),BorderThickness=new(1),Padding=new Thickness(18,14,18,14),Margin=new Thickness(0,0,0,10)};
        (host??Page).Children.Add(border);
        return border;
    }
    private void EmptyState(Panel host,string glyph,string title,string caption,Button action)
    {
        var group=new StackPanel{Margin=new(8,20,8,20),HorizontalAlignment=HorizontalAlignment.Center};
        var icon=Label(glyph,28,"Teal");icon.FontFamily=icons;icon.TextAlignment=TextAlignment.Center;
        group.Children.Add(icon);
        var name=Label(title,18,"Ink",true);name.TextAlignment=TextAlignment.Center;name.Margin=new(0,12,0,5);
        group.Children.Add(name);
        var help=Label(caption,13,"Muted");help.TextAlignment=TextAlignment.Center;help.MaxWidth=390;
        group.Children.Add(help);
        action.Margin=new(0,16,0,0);action.Tag="LensButton";action.Background=Brush("Inset");
        action.HorizontalAlignment=HorizontalAlignment.Center;action.Foreground=Brush("Teal");group.Children.Add(action);
        Card(group,host);
    }
    private void Row(string title,string description,FrameworkElement control,Panel? owner=null)
    {
        var grid=new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition {Width=GridLength.Auto});
        var details=new StackPanel {Margin=new Thickness(0,0,15,0),VerticalAlignment=VerticalAlignment.Center};
        details.Children.Add(Label(title,15,"Ink",true));
        if(description.Length>0)
        {
            var hint=Label(description,13,"Muted");
            hint.LineHeight=19;
            hint.Margin=new Thickness(0,4,0,0);
            details.Children.Add(hint);
        }
        grid.Children.Add(details);
        control.VerticalAlignment=VerticalAlignment.Center;
        Grid.SetColumn(control,1);
        grid.Children.Add(control);
        void ArrangeRow(double width)
        {
            bool stack=width>0&&control.DesiredSize.Width>width*.57;
            if(stack==(grid.RowDefinitions.Count>0))return;
            grid.RowDefinitions.Clear();
            if(stack)
            {
                grid.RowDefinitions.Add(new(){Height=GridLength.Auto});
                grid.RowDefinitions.Add(new(){Height=GridLength.Auto});
            }
            Grid.SetColumn(control,stack?0:1);Grid.SetRow(control,stack?1:0);
            details.Margin=stack?new(0,0,0,10):new(0,0,15,0);
        }
        grid.SizeChanged+=(_,e)=>{if(e.WidthChanged)ArrangeRow(e.NewSize.Width);};
        Card(grid,owner);
    }
    private WrapPanel Buttons(params Button[] buttons)
    {
        var panel=new WrapPanel();
        foreach(var item in buttons)
        {
            item.Margin=new Thickness(0,2,6,2);
            if(item.Style==null)item.SetResourceReference(BackgroundProperty,"Hover");
            panel.Children.Add(item);
        }
        return panel;
    }
    private void Switch(string title,string description,bool state,Action<bool> save)
    {
        var btn=new Button {Width=50,Height=28,Padding=new Thickness(4),ToolTip=title};
        AutomationProperties.SetName(btn,title);
        var knob=new TranslateTransform();
        var dot=new System.Windows.Shapes.Ellipse {Width=19,Height=19,RenderTransform=knob};
        btn.Content=dot;
        btn.HorizontalContentAlignment=HorizontalAlignment.Left;
        void Refresh()
        {
            btn.Background=Brush(state?"Teal":"Line");
            dot.Fill=state?Brush("Base"):Brush("Muted");
            double from=knob.X;
            knob.X=state?22:0;
            knob.BeginAnimation(TranslateTransform.XProperty,Motion.Enabled&&btn.IsVisible?
                Motion.Tween(from,knob.X,350,spring:true):null);
            AutomationProperties.SetHelpText(btn,state?"Activado":"Desactivado");
        }
        Refresh();
        btn.Click+=(_,_)=>
        {
            state=!state;
            save(state);
            Persist();
            Refresh();
        };
        Row(title,description,btn);
    }
    private ComboBox Choice(string label,IEnumerable<string> items,int selected,Action<int> change,double width=214)
    {
        var combo=new ComboBox {Width=width};
        foreach(string item in items)combo.Items.Add(item);
        combo.SelectedIndex=Math.Clamp(selected,0,Math.Max(0,combo.Items.Count-1));
        AutomationProperties.SetName(combo,label);
        combo.SelectionChanged+=(_,_)=>
        {
            if(combo.SelectedIndex>=0){change(combo.SelectedIndex);Persist();}
        };
        return combo;
    }
    private TextBox FieldBox(string text,string hint,bool multi=false)
    {
        var box=new TextBox { Text=text,ToolTip=hint,MinWidth=94,AcceptsReturn=multi,
            TextWrapping=multi?TextWrapping.Wrap:TextWrapping.NoWrap,MaxLength=multi?6000:250,
            VerticalScrollBarVisibility=multi?ScrollBarVisibility.Auto:ScrollBarVisibility.Disabled,
            Margin=new Thickness(0,3,0,7) };
        if(multi) { box.Height=92;box.VerticalContentAlignment=VerticalAlignment.Top; }
        AutomationProperties.SetName(box,hint);
        return box;
    }
    private void Form(string label,TextBox field,string button,Action<string> submit,Panel? parent=null)
    {
        var content=new StackPanel();
        content.Children.Add(Label(label,13,"Muted",true));
        var row=new DockPanel();
        var save=Btn(button,()=>submit(field.Text.Trim()),"Primary");
        save.Margin=new Thickness(9,0,0,4);
        DockPanel.SetDock(save,Dock.Right);
        row.Children.Add(save);
        row.Children.Add(field);
        field.KeyDown+=(_,e)=>{if(e.Key==Key.Enter&&!field.AcceptsReturn){e.Handled=true; submit(field.Text.Trim());}};
        content.Children.Add(row);
        Card(content,parent);
    }
    private void Refresh(bool forget=false)
    {
        double offset=PageScroll.VerticalOffset;
        Persist(forget);
        ShowPage(section);
        PageScroll.ScrollToVerticalOffset(offset);
    }
    private void DictationPage()
    {
        Heading("Tu forma de escribir","Mantén pulsado el atajo para dictar. Para hablar sin mantenerlo, pulsa dos veces y vuelve a pulsar para terminar.");
        string[] langs=["es","auto","en","fr","pt","it","de","ja","zh","ko"];
        Row("Idioma","Idioma del reconocimiento de voz.",Choice("Idioma",["Español","Detección automática","Inglés","Francés","Portugués","Italiano","Alemán","Japonés","Chino","Coreano"],Array.IndexOf(langs,Options.Language),i=>Options.Language=langs[i]));
        Row("Transcripción","Ambos modelos funcionan en este equipo.",Choice("Modelo de voz",["Rápida · Base","Precisa · Small"],Options.Precise?1:0,i=>Options.Precise=i==1));
        Row("Acabado","Literal conserva tus palabras. Ligero limpia pausas y espacios. Pulido usa el modelo local.",Choice("Acabado",["Literal","Ligero","Pulido"],Options.Finish,i=>Options.Finish=i));
        Switch("Vista previa","Muestra fragmentos mientras hablas.",Options.LivePreview,b=>Options.LivePreview=b);
        Heading("Tono por aplicación","Se usa con el acabado Pulido.");
        string[] tones=["Natural","Formal","Casual","Muy casual","Entusiasta","Profesional","Conciso"];
        string[] contexts=["Chat personal","Chat de trabajo","Correo","Otras aplicaciones"];
        for(int i=0;i<contexts.Length;i++)
        {
            int index=i;
            Row(contexts[i],"",Choice(contexts[i],tones,Array.IndexOf(tones,Options.Tones[index]),x=>Options.Tones[index]=tones[x]));
        }
        Heading("Diccionario y atajos de texto","Indica cómo quieres escribir un nombre o expandir una frase. Las sustituciones se aplican una vez.");
        var box=new StackPanel();
        var heard=FieldBox("","Frase hablada");
        var written=FieldBox("","Texto de sustitución",true);
        box.Children.Add(Label("Cuando diga",13,"Muted"));
        box.Children.Add(heard);
        box.Children.Add(Label("Escribir",13,"Muted"));
        box.Children.Add(written);
        void Add(bool snippet)
        {
            string term=heard.Text.Trim(),value=written.Text.Trim();
            if(term.Length==0||value.Length==0){Notice("Completa ambos textos.",true);return;}
            Profile.Words.RemoveAll(x=>TextUtil.Key(x.Heard)==TextUtil.Key(term));
            Profile.Words.Insert(0,new(term,value,snippet));
            Refresh();
        }
        box.Children.Add(Buttons(Btn("Añadir palabra",()=>Add(false),"Primary"),Btn("Crear atajo",()=>Add(true),"Ghost"),Btn("Importar TSV",ImportWords,"Ghost")));
        Card(box);
        foreach(var word in Profile.Words.ToArray())
            Row(word.Heard,word.Replacement.Limit(150),Buttons(
                Btn("Editar",()=>{heard.Text=word.Heard;written.Text=word.Replacement;heard.BringIntoView();},"Ghost"),
                Btn("Quitar",()=>{Profile.Words.Remove(word);Refresh(true);},"Ghost")));
    }
    private void ImportWords()
    {
        var picker=new OpenFileDialog {Filter="Diccionario · dos columnas separadas por tabulador|*.tsv;*.txt"};
        if(picker.ShowDialog(this)!=true)return;
        var words=File.ReadLines(picker.FileName).Take(500).Select(line=>line.Split('\t',2))
            .Where(p=>p.Length==2 && p[0].Trim().Length is >0 and <200 && p[1].Trim().Length is >0 and <2000)
            .Select(p=>new Phrase(p[0].Trim(),p[1].Trim(),false)).ToList();
        int before=Profile.Words.Count;
        Profile.Words=Profile.Words.Concat(words).DistinctBy(w=>TextUtil.Key(w.Heard)).ToList();
        Refresh();
        Notice((Profile.Words.Count-before)+" palabras importadas.");
    }
}
