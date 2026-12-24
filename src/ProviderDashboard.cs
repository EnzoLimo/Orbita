using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace Orbita;

internal partial class MainWindow
{
    private Border ProviderStatus(string text,bool ready)
    {
        return new Border{Background=Brush(ready?"Active":"Inset"),CornerRadius=new CornerRadius(18),
            BorderThickness=new Thickness(1),BorderBrush=Brush("Line"),VerticalAlignment=VerticalAlignment.Center,
            Padding=new Thickness(10,4,10,4),Child=Label(text,12,ready?"Teal":"Muted")};
    }
    private DockPanel ProviderLine(string text,FrameworkElement value,double size=15)
    {
        var line=new DockPanel();
        DockPanel.SetDock(value,Dock.Right);
        line.Children.Add(value);
        line.Children.Add(Label(text,size));
        return line;
    }
    private void AccountDashboard()
    {
        var signed=ChatSignedIn;
        var ready=ChatReady;
        var node=File.Exists(ChatAccount.Node);
        HeaderTools(ProviderStatus("●  "+(Connecting?"Comprobando":ready?"Conectado":signed?"Por confirmar":"Sin conexión"),ready),HorizontalAlignment.Left);
        var top=new DockPanel();
        var avatar=Badge("\uE77B",0,98);
        avatar.Margin=new Thickness(0,0,22,0);
        DockPanel.SetDock(avatar,Dock.Left);top.Children.Add(avatar);
        Button action=Connecting?Btn("Cancelar",CancelLogin):!node?Btn("Revisar",()=>LegacyPage(AccountPage)):
            signed?Btn("Desconectar",async()=>await AccountOp("logout")):
            Btn("Iniciar sesión",async()=>await AccountOp("login"),"Primary");
        action.Tag="LensButton";
        DockPanel.SetDock(action,Dock.Right);top.Children.Add(action);
        var info=new StackPanel{VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,14,0)};
        info.Children.Add(Label(Connecting?"Conectando con ChatGPT":signed?"Cuenta conectada":"Conecta tu cuenta",21,"Ink",true));
        var status=Label(!node?"Completa la instalación de Node.js.":Connecting?"Termina la autorización en el navegador.":
            ready?$"{gptModels.Count} modelos del plan":signed?"Revisa los límites de tu plan antes de usarlo.":"Usa tu plan de ChatGPT sin clave API.",16,"Muted");
        status.Margin=new Thickness(0,5,0,0);info.Children.Add(status);
        top.Children.Add(info);
        var hero=Surface(top,true,0,32);
        hero.Margin=new Thickness(0,6,0,26);
        Page.Children.Add(hero);
        if(accountNote!="")Page.Children.Add(Label(accountNote,14,"Muted"));

        var settings=new StackPanel();
        settings.Children.Add(Label("Configuración",20,"Ink",true));
        var slot=Options.Models.FirstOrDefault()??new ModelSlot();
        var ids=Available().Where(x=>x=="auto"||x.StartsWith("GPT:")).Distinct().ToList();
        if(!ids.Contains(slot.Id))ids.Insert(0,slot.Id);
        var select=Choice("Modelo principal",ids.Select(Pretty),ids.IndexOf(slot.Id),i=>{
            ChooseModel(Options.Models.Count==0?-1:0,ids[i]);
            ShowPage("ChatGPT");
        },152);
        void Setting(string title,FrameworkElement control)
        {
            settings.Children.Add(new Border{BorderBrush=Brush("Line"),BorderThickness=new Thickness(0,0,0,1),
                Padding=new Thickness(0,20,0,20),Child=ProviderLine(title,control)});
        }
        Setting("Modelo principal",select);
        Setting("Leer acciones en voz alta",Toggle(Options.Speak,v=>{Options.Speak=v;Persist();},"Leer acciones en voz alta"));
        var caption=Label("Razonamiento GPT",15);
        caption.Margin=new Thickness(0,18,0,8);settings.Children.Add(caption);
        string[] levels=["low","medium","high"];
        var range=new Slider{Style=(Style)FindResource("EffortSlider"),Minimum=0,Maximum=2,TickFrequency=1,IsSnapToTickEnabled=true,IsMoveToPointEnabled=true,
            IsEnabled=(slot.Id=="auto"||slot.Id.StartsWith("GPT:"))&&Options.Models.Count>0,
            Value=Math.Max(0,Array.IndexOf(levels,slot.Effort)),Foreground=Brush("Teal")};
        AutomationProperties.SetName(range,"Razonamiento GPT");
        range.ValueChanged+=(_,_)=>{
            if(Options.Models.Count==0||Options.Models[0].Id!=slot.Id)return;
            Options.Models[0]=Options.Models[0] with{Effort=levels[(int)Math.Round(range.Value)]};
            DrawModels();Persist();
        };
        settings.Children.Add(range);
        var legend=new Grid{Margin=new Thickness(0,4,0,22)};
        foreach(var pair in new[]{("Bajo",HorizontalAlignment.Left),("Medio",HorizontalAlignment.Center),("Alto",HorizontalAlignment.Right)})
        {
            var item=Label(pair.Item1,12,"Muted");item.HorizontalAlignment=pair.Item2;legend.Children.Add(item);
        }
        settings.Children.Add(legend);
        settings.Children.Add(Btn(signed&&!ready?"Revisar y confirmar cuota":"Cuentas y límites",()=>LegacyPage(AccountPage),signed&&!ready?"Primary":null));

        var usage=new StackPanel();
        usage.Children.Add(Label("Uso local de Órbita",20,"Ink",true));
        var today=DateTime.Today;
        var start=new DateTime(today.Year,today.Month,1);
        var month=Profile.Stats.Where(x=>x.Day.Date>=start&&x.Day.Date<=today).Sum(x=>x.Turns);
        var days=Enumerable.Range(-6,7).Select(i=>today.AddDays(i)).ToArray();
        var turns=days.Select(day=>Profile.Stats.Where(x=>x.Day.Date==day).Sum(x=>x.Turns)).ToArray();
        var total=Label($"Interacciones este mes  ·  {month:N0}",16);
        total.Margin=new Thickness(0,26,0,10);usage.Children.Add(total);
        usage.Children.Add(Label($"Últimos siete días  ·  {turns.Sum():N0}",15,"Muted"));
        var plot=new Grid{Height=184,Margin=new Thickness(0,36,0,0)};
        for(int i=0;i<5;i++)plot.Children.Add(new Border{Height=1,Background=Brush("Line"),VerticalAlignment=VerticalAlignment.Top,Margin=new Thickness(0,45*i,0,0)});
        var bars=new UniformGrid{Rows=1,Columns=7};
        var names=new UniformGrid{Rows=1,Columns=7};
        string[] tones=["#6BD9F3","#77D2FA","#84C5FB","#90B6FB","#A6A7FE","#B09CFF","#BF96FC"];
        for(int i=0;i<7;i++)
        {
            var color=SystemParameters.HighContrast?Brush("Teal"):OrbitGlyph.ColorBrush(tones[i]);
            var bar=new Border{Width=24,Height=turns[i]*170d/Math.Max(1,turns.Max()),CornerRadius=new CornerRadius(5,5,0,0),
                VerticalAlignment=VerticalAlignment.Bottom,Margin=new Thickness(0,0,0,3),Background=color,ToolTip=$"{days[i]:d} · {turns[i]}"};
            AutomationProperties.SetName(bar,$"{days[i]:d} · {turns[i]} interacciones");
            bars.Children.Add(bar);
            var dayName=Label(days[i].ToString("ddd",CultureInfo.GetCultureInfo("es-PE")),12,"Muted");
            dayName.HorizontalAlignment=HorizontalAlignment.Center;names.Children.Add(dayName);
        }
        plot.Children.Add(bars);
        if(turns.Sum()==0)
        {
            var empty=Label("Sin actividad esta semana",14,"Muted");empty.HorizontalAlignment=HorizontalAlignment.Center;plot.Children.Add(empty);
        }
        usage.Children.Add(plot);usage.Children.Add(names);
        Page.Children.Add(Columns(24,(1,Surface(settings,false,0,26)),(1,Surface(usage,false,2,26))));
        var note=Label("El gráfico incluye todos los modos de Órbita. Consulta la cuota de ChatGPT en Cuentas y límites.",13,"Muted");
        note.Margin=new Thickness(0,20,0,0);Page.Children.Add(note);
    }

    private void ModelsDashboard()
    {
        var available=Available().Distinct().ToList();
        var live=ActiveModels(false);
        var selected=Options.Models.FirstOrDefault()?.Id??"auto";
        void Manage()=>LegacyPage(ModelsPage);
        var search=FieldBox("","Buscar modelo");
        search.Width=218;search.Margin=new Thickness(0);
        var field=new Grid{Margin=new Thickness(0,0,10,0)};
        field.Children.Add(search);
        var hint=Label("Buscar modelo…",13,"Muted");hint.Margin=new Thickness(14,0,0,0);hint.IsHitTestVisible=false;field.Children.Add(hint);
        var tools=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
        tools.Children.Add(field);
        var filters=new StackPanel{Orientation=Orientation.Horizontal};
        tools.Children.Add(new Border{CornerRadius=new CornerRadius(23),Background=Brush("Inset"),BorderBrush=Brush("Line"),
            BorderThickness=new Thickness(1),Padding=new Thickness(3),Child=filters});
        HeaderTools(tools,HorizontalAlignment.Center);
        var board=new StackPanel();
        Page.Children.Add(board);
        var filter=0;
        string? Pick(string role)
        {
            try{return Routing.Resolve(new ModelSlot("auto",role),"",role=="Imágenes"?ActiveModels(true):live,Options.Routes).Id;}
            catch(InvalidOperationException){return null;}
        }
        var selections=roles.ToDictionary(x=>x,Pick);
        string[] fast=["General","Síntesis"], deep=["Código","Revisión","Investigación"];
        int Count(string id,string[] jobs)=>jobs.Count(job=>id=="auto"?selections[job]!=null:selections[job]==id);
        var labels=new[]{"Todos","Rápidos","Potentes"};
        Border Tile(string id,int tint)
        {
            bool use=selected==id, auto=id=="auto", gpt=id.StartsWith("GPT:");
            bool active=auto||live.Contains(id);
            var provider=auto?"Órbita":gpt?"ChatGPT":id==GeminiWeb.Id?"Google":id.StartsWith("Anthropic:")?"Claude Code":"API · pago aparte";
            var body=new StackPanel();
            var head=new DockPanel{Height=48,Margin=new Thickness(0,0,0,16)};
            var icon=Badge(auto?"\uE945":gpt?"\uE8BD":"\uE950",tint,38);
            icon.Margin=new Thickness(0,0,9,0);DockPanel.SetDock(icon,Dock.Left);head.Children.Add(icon);
            var flag=ProviderStatus(use?"Elegido":active?"Disponible":"En pausa",use);
            DockPanel.SetDock(flag,Dock.Right);head.Children.Add(flag);
            var texts=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
            var name=Label(Pretty(id),15,"Ink",true);name.TextWrapping=TextWrapping.NoWrap;
            name.TextTrimming=TextTrimming.CharacterEllipsis;name.ToolTip=Pretty(id);
            texts.Children.Add(name);texts.Children.Add(Label(provider,12,"Muted"));head.Children.Add(texts);
            body.Children.Add(head);
            void Meter(string title,string[] jobs)
            {
                int n=Count(id,jobs);
                var line=ProviderLine(title,Label($"{n} / {jobs.Length}",12,"Ink",true),13);
                body.Children.Add(line);
                var track=new Grid{Height=9,Margin=new Thickness(0,6,0,14)};
                track.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(n,GridUnitType.Star)});
                track.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(jobs.Length-n,GridUnitType.Star)});
                var rail=new Border{Background=Brush("Line"),CornerRadius=new CornerRadius(6)};
                Grid.SetColumnSpan(rail,2);track.Children.Add(rail);
                if(n!=0)track.Children.Add(new Border{Background=Brush("Spectrum"),CornerRadius=new CornerRadius(6)});
                track.ToolTip=string.Join(" · ",jobs);
                body.Children.Add(track);
            }
            Meter("General y síntesis",fast);Meter("Análisis y código",deep);Meter("Imágenes",["Imágenes"]);
            var choose=Btn(!active?"Revisar acceso":use?"En uso":"Usar",()=>{
                if(!active){if(gpt)ShowPage("ChatGPT");else Manage();return;}
                if(!use){ChooseModel(Options.Models.Count==0?-1:0,id);selected=id;Render();}
            },use?"Primary":null);
            choose.Tag="LensButton";choose.ToolTip=active&&use?"Modelo principal":active?"Elegir como modelo principal":"Ver conexión y permisos";
            body.Children.Add(choose);
            return Surface(body,use,tint,17);
        }
        Border Source(string title,string subtitle,int tint,string glyph,Action select)
        {
            var box=new StackPanel();
            var icon=Badge(glyph,tint,50);icon.HorizontalAlignment=HorizontalAlignment.Center;
            box.Children.Add(icon);
            var heading=Label(title,18,"Ink",true);heading.Margin=new Thickness(0,12,0,9);
            heading.TextAlignment=TextAlignment.Center;box.Children.Add(heading);
            var note=Label(subtitle,14,"Muted");note.MinHeight=94;note.TextAlignment=TextAlignment.Center;box.Children.Add(note);
            var connect=Btn("Configurar",select);connect.Tag="LensButton";
            box.Children.Add(connect);
            return Surface(box,false,tint,17);
        }
        void Render()
        {
            board.Children.Clear();filters.Children.Clear();
            for(int i=0;i<labels.Length;i++)
            {
                int at=i;
                var b=Btn(labels[i],()=>{filter=at;Render();},at==filter?"Primary":"Ghost");
                b.FontSize=13;b.Padding=new Thickness(10,6,10,6);b.Tag="LensButton";
                b.ToolTip=at==1?"Asignados a tareas generales o síntesis":at==2?"Asignados a código, revisión o investigación":"Mostrar todos";
                filters.Children.Add(b);
            }
            var term=TextUtil.Key(search.Text.Trim());
            bool Match(string name)=>TextUtil.Key(name).Contains(term,StringComparison.Ordinal);
            var ids=available.Where(id=>(Match(Pretty(id))||id.StartsWith("GPT:")&&Match("ChatGPT"))&&
                (filter==0||Count(id,filter==1?fast:deep)>0)).OrderByDescending(id=>id==selected).ThenByDescending(id=>Options.FavoriteModels.Contains(id)).ToList();
            var cards=new List<FrameworkElement>();
            foreach(var id in ids.Take(24))cards.Add(Tile(id,cards.Count%3));
            if(filter==0&&gptModels.Count==0&&Match("ChatGPT"))cards.Add(Source("ChatGPT","Conecta una cuenta y confirma los límites de tu plan para ver sus modelos.",1,"\uE77B",()=>ShowPage("ChatGPT")));
            if(filter==0&&!ClaudeReady&&Match("Claude API"))cards.Add(Source("Claude API","Requiere una clave. El proveedor factura las consultas de forma independiente.",2,"\uE950",Manage));
            foreach(var row in cards.Chunk(3))
            {
                var elements=row.Concat(Enumerable.Range(0,3-row.Length).Select(_=>(FrameworkElement)new Border())).ToArray();
                var line=Columns(20,(1,elements[0]),(1,elements[1]),(1,elements[2]));
                line.Margin=new Thickness(0,0,0,16);board.Children.Add(line);
            }
            if(cards.Count==0)board.Children.Add(Label("No hay modelos para esta búsqueda.",15,"Muted"));
            else if(ids.Count>24)board.Children.Add(Label($"Se muestran 24 de {ids.Count} modelos. Usa el buscador para filtrar.",13,"Muted"));
            if(providerNote!="")board.Children.Add(Label(providerNote,14,"Muted"));
            board.Children.Add(ProviderLine("Las barras indican cuántas tareas usan cada modelo en la selección automática.",Btn("Conexiones y reglas",Manage),13));
        }
        search.TextChanged+=(_,_)=>{hint.Visibility=search.Text.Length==0?Visibility.Visible:Visibility.Collapsed;Render();};
        Render();
    }
}
