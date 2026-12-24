using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;

namespace Orbita;

internal partial class MainWindow
{
    private Border ControlRow(string text,FrameworkElement control,string? glyph=null)
    {
        var row=new DockPanel {MinHeight=53};
        DockPanel.SetDock(control,Dock.Right);
        row.Children.Add(control);
        if(glyph!=null)
            row.Children.Add(new TextBlock{Text=glyph,FontFamily=icons,FontSize=17,Foreground=Brush("Muted"),
                VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,10,0)});
        var caption=Label(text);
        caption.Margin=new Thickness(0,3,8,3);
        row.Children.Add(caption);
        return new Border{Child=row,BorderBrush=Brush("Line"),BorderThickness=new Thickness(0,1,0,0)};
    }

    private CheckBox PreferenceToggle(string title,bool value,Action<bool> change)
        =>Toggle(value,on=>{change(on);Persist();},title);

    private void AgentDashboard()
    {
        var enabled=Label(mode==Mode.Agent?"Activo":"Modo "+(mode==Mode.Look?"Ver pantalla":mode==Mode.Dictate?"Dictado":"Guía"),14,"Teal");
        enabled.Margin=new Thickness(9,0,0,0);
        var selector=Toggle(mode==Mode.Agent,on=>{
            SetMode(on?Mode.Agent:Mode.Guide);
            enabled.Text=on?"Activo":"Modo Guía";
        },"Usar modo Agente en el asistente");
        selector.ToolTip="Alterna el modo del asistente entre Agente y Guía. Los permisos se gestionan por separado.";
        selector.IsEnabled=phase==Phase.Idle;
        var top=new StackPanel{Orientation=Orientation.Horizontal};
        top.Children.Add(selector);
        top.Children.Add(enabled);
        HeaderTools(top,HorizontalAlignment.Left);

        var presets=new StackPanel();
        var instructions=new StackPanel();
        var access=new StackPanel();
        var editor=FieldBox(Options.Rules,"Instrucciones para las respuestas",true);
        editor.Height=300;
        editor.MaxLength=Math.Max(700,Options.Rules.Length);
        editor.FontSize=15;
        editor.Margin=new Thickness(0,16,0,8);
        var counter=Label("",12,"Muted");
        counter.HorizontalAlignment=HorizontalAlignment.Right;
        var choices=new List<Button>();
        var drafts=new List<string>();
        int current=0;
        var save=new Button{Content="Guardar",Style=(Style)FindResource("Primary")};
        save.Click+=(_,_)=>{
            Options.Rules=editor.Text.Trim();
            Persist();
            editor.Text=Options.Rules;
            drafts[0]=Options.Rules;
            Count();
            Notice("Instrucciones guardadas.");
        };
        void Count()
        {
            bool changed=editor.Text.Trim()!=Options.Rules;
            save.IsEnabled=changed&&editor.Text.Length<=700;
            counter.Text=(changed?"Sin guardar   ·   ":"")+editor.Text.Length+" / 700";
            counter.Foreground=Brush(editor.Text.Length>700?"Error":"Muted");
        }
        editor.TextChanged+=(_,_)=>Count();
        instructions.Children.Add(Label("Instrucciones",17,"Ink",true));
        instructions.Children.Add(editor);
        instructions.Children.Add(counter);
        void Preset(string name,string example,int tint)
        {
            int index=choices.Count;
            drafts.Add(example);
            var tile=Btn(name,()=>{
                if(current==index)return;
                drafts[current]=editor.Text;
                current=index;
                editor.Text=drafts[index];
                for(int i=0;i<choices.Count;i++){
                    choices[i].Background=Brush(index==i?"Active":"Inset");
                    choices[i].BorderBrush=Brush(index==i?"Teal":"Line");
                }
                editor.Focus();
            });
            choices.Add(tile);
            tile.ToolTip=index==0?"Tus instrucciones":"Cargar ejemplo para editar antes de guardar";
            var item=new DockPanel();
            var badge=Badge("\uE945",tint,32);
            badge.Margin=new Thickness(0,0,10,0);
            item.Children.Add(badge);
            item.Children.Add(Label(name));
            tile.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            tile.Tag="Suggestion";
            tile.BorderThickness=new Thickness(1);
            tile.Padding=new Thickness(10,11,10,11);
            tile.Content=item;
            tile.Margin=new Thickness(0,0,0,12);
            presets.Children.Add(tile);
        }
        Preset("Asistente de trabajo",Options.Rules,0);
        Preset("Resumen diario","Resume lo esencial en tres puntos. Separa las tareas de hoy de los compromisos pendientes.",1);
        Preset("Revisión de código","Empieza por los errores reproducibles. Explica su impacto y sugiere una prueba para cada corrección.",2);
        choices[0].Background=Brush("Active");
        choices[0].BorderBrush=Brush("Teal");
        if(Options.Rules.Length==0)
            editor.Text="Responde de forma breve y directa. Antes de ejecutar una acción, explica qué vas a hacer.";
        Count();
        access.Children.Add(Label("Permisos",17,"Ink",true));
        void Permission(string text,string icon,bool state,Action<bool> update)
        {
            var toggle=PreferenceToggle(text,state,update);
            access.Children.Add(ControlRow(text,toggle,icon));
        }
        Permission("Leer pantalla","\uE7F4",Options.Vision,v=>Options.Vision=v);
        Permission("Crear recordatorios","\uEA8F",Options.Scheduling,v=>Options.Scheduling=v);
        Permission("Abrir aplicaciones","\uE8A7",Options.Launch,v=>Options.Launch=v);
        Permission("Editar selección","\uE70F",Options.Edit,v=>Options.Edit=v);
        Permission("Control del escritorio","\uE962",Options.Control,v=>Options.Control=v);
        var more=Btn("Más permisos y rutinas",()=>LegacyPage(AgentPage),"Ghost");
        more.Margin=new Thickness(0,16,0,0);
        access.Children.Add(more);
        var cards=Columns(22,(1,Surface(presets)),(1,Surface(instructions,true)),(1,Surface(access)));
        Page.Children.Add(new Border{BorderBrush=Brush("Line"),BorderThickness=new Thickness(0,1,0,1),Padding=new Thickness(0,80,0,80),Child=cards});
        var test=Btn("Probar",()=>{
            var draftText=editor.Text.Trim();
            if(draftText.Length==0){Notice("Escribe instrucciones antes de probarlas.",true);return;}
            if(ComposerText.Text.Length!=0){Notice("Hay un borrador en el asistente. Guárdalo antes de probar.",true);return;}
            Prepare(draftText+"\n\nEjemplo de prueba: organiza un plan de trabajo en tres pasos.");
        },"Ghost");
        test.ToolTip="Prepara un ejemplo en el asistente sin enviarlo";
        test.MinWidth=save.MinWidth=106;
        var footer=Buttons(test,save);
        footer.HorizontalAlignment=HorizontalAlignment.Right;
        footer.Margin=new Thickness(0,18,0,0);
        Page.Children.Add(footer);
    }

    private void ConnectionsDashboard()
    {
        if(connecting!=null){GooglePanel();return;}
        var intro=Label("Servicios que Órbita puede usar cuando lo pides.",16,"Muted");
        intro.Margin=new Thickness(0,0,0,28);
        Page.Children.Add(intro);
        void Manage()=>LegacyPage(ConnectionsPage);
        Border Service(string title,string glyph,int tint,string status,bool configured,string verb,Action click)
        {
            var layout=new StackPanel();
            var icon=Badge(glyph,tint,70);
            icon.CornerRadius=new CornerRadius(19);
            if(!SystemParameters.HighContrast&&!Options.Light)
            {
                var color=Accent(tint);
                icon.Background=new LinearGradientBrush(Color.FromRgb(211,250,251),color,65);
                icon.Effect=new System.Windows.Media.Effects.DropShadowEffect{BlurRadius=32,Opacity=.42,ShadowDepth=0,Color=color};
                ((TextBlock)icon.Child).Foreground=Brush("Base");
            }
            icon.HorizontalAlignment=HorizontalAlignment.Center;
            icon.Margin=new Thickness(0,10,0,14);
            layout.Children.Add(icon);
            var heading=Label(title,21,"Ink",true);
            heading.HorizontalAlignment=HorizontalAlignment.Center;
            layout.Children.Add(heading);
            var info=Label("●  "+status,15,configured?"Teal":"Muted");
            info.HorizontalAlignment=HorizontalAlignment.Center;
            info.Margin=new Thickness(0,6,0,24);
            layout.Children.Add(info);
            var action=Btn(verb,click,configured?null:"Primary");
            action.Height=42;
            action.FontSize=16;
            action.Margin=new Thickness(0,0,0,4);
            System.Windows.Automation.AutomationProperties.SetName(action,verb+" · "+title);
            layout.Children.Add(action);
            return Surface(layout,false,tint,24);
        }
        bool google=Profile.Google!=null,notes=Profile.Notebook.Length!=0,files=Profile.Folders.Count>0;
        bool appsConfigured=Profile.Apps.Count!=0,tools=Profile.Servers.Count!=0;
        Border Google(string title,string icon,int tint)=>Service(title,icon,tint,google?"Google vinculado":"Sin vincular",google,google?"Gestionar":"Conectar",google?Manage:StartLogin);
        void Folder(bool notebook)
        {
            if(testing)return;
            var picker=new OpenFolderDialog{Title=notebook?"Carpeta de notas Markdown":"Autorizar carpeta para buscar archivos"};
            if(picker.ShowDialog(this)!=true)return;
            if(notebook)
            {
                try{Agent.NotePath(picker.FolderName,"Prueba");}
                catch(InvalidOperationException ex){Notice(ex.Message,true);return;}
                Profile.Notebook=picker.FolderName;
            }
            else if(!Profile.Folders.Contains(picker.FolderName,StringComparer.OrdinalIgnoreCase))
                Profile.Folders.Add(picker.FolderName);
            Refresh();
        }
        var top=Columns(22,
            (1,Google("Google Docs","\uE8A5",0)),
            (1,Service("Aplicaciones","\uE8A9",1,appsConfigured?$"{Profile.Apps.Count} accesos":"Sin accesos propios",appsConfigured,appsConfigured?"Gestionar":"Añadir",Manage)),
            (1,Service("Archivos","\uE8B7",2,files?$"{Profile.Folders.Count} carpetas":"Sin carpetas",files,files?"Gestionar":"Conectar",files?Manage:()=>Folder(false))));
        top.Margin=new Thickness(0,0,0,20);
        Page.Children.Add(top);
        Page.Children.Add(Columns(22,
            (1,Service("Notas","\uE70B",1,notes?"Carpeta elegida":"Sin carpeta",notes,notes?"Gestionar":"Conectar",notes?Manage:()=>Folder(true))),
            (1,Service("Extensiones MCP","\uE71B",2,tools?$"{Profile.Servers.Count} servidores":"Sin servidores",tools,tools?"Gestionar":"Conectar",Manage)),
            (1,Google("Google Tasks","\uE9D5",0))));
        var privacy=new DockPanel{Margin=new Thickness(0,20,0,0)};
        var review=Btn("Ver permisos",Manage,"Ghost");
        review.Foreground=Brush("Teal");
        DockPanel.SetDock(review,Dock.Right);
        privacy.Children.Add(review);
        privacy.Children.Add(IconLabel("\uEA18","Google Docs y Tasks comparten la autorización."));
        Page.Children.Add(privacy);
    }

    private void SettingsDashboard()
    {
        var nav=new StackPanel();
        var center=new StackPanel();
        var preview=new StackPanel();
        preview.Children.Add(Label("Vista previa",17,"Ink",true));
        var canvas=new Grid{Height=522,Background=Brush("Surface")};
        if(!SystemParameters.HighContrast)
        {
            foreach(var (x,y,shade) in new[]{(.16,.56,"#4CBFBD"),(.76,.45,"#897BF6"),(.48,.25,"#3685C3")})
            {
                var glow=new RadialGradientBrush(OrbitGlyph.ColorOf(shade),Colors.Transparent){
                    Center=new Point(x,y),GradientOrigin=new Point(x,y),RadiusX=.75,RadiusY=.46,Opacity=Options.Light?.17:.37};
                canvas.Children.Add(new Border{Background=glow});
            }
        }
        var island=new StackPanel {Orientation=Orientation.Horizontal};
        island.Children.Add(new OrbitGlyph{Width=20,Height=20,Compact=true,Light=Options.Light});
        var text=Label("Escuchando",12);
        text.Margin=new Thickness(7,0,14,0);
        island.Children.Add(text);
        island.Children.Add(new System.Windows.Shapes.Path{Data=Geometry.Parse("M 0 6 C 6 6 8 6 12 3 S 20 0 24 6 S 32 13 36 6 S 44 3 48 6 L 58 6"),
            Stroke=Brush("Spectrum"),StrokeThickness=1.8,VerticalAlignment=VerticalAlignment.Center});
        island.Children.Add(new TextBlock{Text="\uE720",FontFamily=icons,FontSize=14,Foreground=Brush("Muted"),VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(10,0,0,0)});
        var capsule=new Border{Background=Brush("Base"),CornerRadius=new CornerRadius(25),Padding=new Thickness(13,8,13,8),
            BorderBrush=Brush("Rim"),BorderThickness=new Thickness(1),HorizontalAlignment=HorizontalAlignment.Center,
            Child=island,Margin=new Thickness(0,16,0,16),ToolTip="Vista de ejemplo. No activa el micrófono."};
        void Position()
        {
            capsule.VerticalAlignment=Options.TopPill?VerticalAlignment.Top:VerticalAlignment.Bottom;
            capsule.Opacity=Options.AlwaysPill?1:.4;
        }
        Position();
        canvas.Children.Add(capsule);
        preview.Children.Add(new Border{Child=canvas,Padding=new Thickness(1),Margin=new Thickness(0,16,0,0),
            BorderBrush=Brush("Line"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(12),Background=Brush("Surface")});

        StackPanel Block(string title)
        {
            var stack=new StackPanel();
            var heading=Label(title,17,"Ink",true);
            heading.Margin=new Thickness(0,0,0,12);
            stack.Children.Add(heading);
            var card=Surface(stack,false,0,18);
            card.Margin=new Thickness(0,0,0,18);
            center.Children.Add(card);
            return stack;
        }
        void Option(Panel owner,string caption,bool initial,Action<bool> set)
            =>owner.Children.Add(ControlRow(caption,PreferenceToggle(caption,initial,set)));
        void Appearance()
        {
            var motion=Block("Apariencia");
            Option(motion,"Reducir animaciones",Options.ReducedMotion,on=>{
                Options.ReducedMotion=Motion.Reduced=on;
                AnimateGlass();
                if(pill!=null)pill.ReducedMotion=on;
                RefreshPointers();
            });
            Option(motion,"Tema claro",Options.Light,on=>{
                Options.Light=on;
                ApplyColors();
                BuildNav();
                BuildModes();
                SetMode(mode);
                ShowPage("Ajustes");
            });
            var floating=Block("Isla flotante");
            Option(floating,"Mostrar isla",Options.AlwaysPill,on=>{
                Options.AlwaysPill=on;
                if(!on&&!compactMode&&!Talking)pill?.Hide();
                Position();
            });
            floating.Children.Add(ControlRow("Posición",Choice("Posición de la isla",["Arriba al centro","Abajo al centro"],
                Options.TopPill?0:1,i=>{Options.TopPill=i==0;pill?.Position(i==0,true);Position();},164)));
        }
        void General()
        {
            var group=Block("General");
            var startup=Toggle(!testing&&LoginStartup.Read()==true,on=>{
                if(testing||LoginStartup.Set(on))return;
                Notice("Windows no permitió cambiar el inicio automático.",true);
                ShowPage("Ajustes");
            },"Iniciar con Windows");
            startup.IsEnabled=!testing;
            group.Children.Add(ControlRow("Iniciar con Windows",startup));
            Option(group,"Modo compacto al abrir",Options.Personal.StartCompact,b=>Options.Personal.StartCompact=b);
            string[] ids=["auto","es","en","pt","fr","it","de","ja","zh"];
            string[] labels=["Windows","Español","English","Português","Français","Italiano","Deutsch","日本語","中文"];
            int selected=Array.IndexOf(ids,Options.Personal.ReplyLanguage);
            group.Children.Add(ControlRow("Idioma de respuesta",Choice("Idioma de respuesta",labels,selected<0?1:selected,
                i=>Options.Personal.ReplyLanguage=ids[i],132)));
            Appearance();
        }
        void Audio()
        {
            var group=Block("Voz");
            var voiceName=Label("",17,"Teal",true);
            group.Children.Add(voiceName);
            var details=Label("",14,"Muted");
            details.Margin=new Thickness(0,8,0,20);
            group.Children.Add(details);
            void UpdateVoice()
            {
                var voice=testing?LiveSettings.Default:LiveSettings.Read()??LiveSettings.Default;
                voiceName.Text=voice.Voice;
                details.Text="Velocidad "+voice.Speed+" % · Reconocimiento local";
            }
            UpdateVoice();
            group.Children.Add(Btn("Configurar voz",()=>{ConfigureLive();UpdateVoice();},"Primary"));
        }
        void Shortcuts()
        {
            var group=Block("Atajos globales");
            foreach(var pair in Options.Keys)group.Children.Add(ControlRow(pair.Key,Label(pair.Value,14,"Teal")));
            group.Children.Add(Btn("Editar atajos",()=>LegacyPage(SettingsPage),"Ghost"));
        }
        void Privacy()
        {
            var group=Block("Privacidad");
            Option(group,"Guardar historial",Options.SaveHistory,b=>Options.SaveHistory=b);
            Option(group,"Memoria",Options.Remember,b=>Options.Remember=b);
            group.Children.Add(Btn("Permisos del agente",()=>ShowPage("Agente"),"Ghost"));
            group.Children.Add(Btn("Gestionar conexiones",()=>ShowPage("Conexiones"),"Ghost"));
        }
        var tabs=new List<Button>();
        void Tab(string caption,Action open)
        {
            int index=tabs.Count;
            var button=Btn(caption,()=>{
                for(int i=0;i<tabs.Count;i++){
                    tabs[i].Background=i==index?Brush("Inset"):Brushes.Transparent;
                    tabs[i].Foreground=Brush(i==index?"Teal":"Muted");
                }
                center.Children.Clear();
                open();
            },"Ghost");
            button.HorizontalContentAlignment=HorizontalAlignment.Left;
            button.Tag="Suggestion";
            button.BorderThickness=new Thickness(0);
            button.Background=index==0?Brush("Inset"):Brushes.Transparent;
            button.Foreground=Brush(index==0?"Teal":"Muted");
            button.Height=40;
            tabs.Add(button);
            nav.Children.Add(button);
        }
        Tab("General",General);
        Tab("Voz",Audio);
        Tab("Atajos",Shortcuts);
        Tab("Privacidad",Privacy);
        Tab("Apariencia",Appearance);
        var menu=Surface(nav,false,0,10);
        menu.VerticalAlignment=VerticalAlignment.Top;
        var sample=Surface(preview,true);
        sample.VerticalAlignment=VerticalAlignment.Top;
        General();
        HeaderTools(Btn("Más ajustes",()=>LegacyPage(SettingsPage),"Ghost"));
        Page.Children.Add(Columns(22,(.52,menu),(1,center),(1,sample)));
    }
}
