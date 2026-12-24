using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Orbita;

internal partial class MainWindow
{
    private sealed record WorkspaceEntry(string Name,string Text,DateTime? Changed,int Kind)
    {
        internal int Bytes {get;}=Encoding.UTF8.GetByteCount(Text);
        internal string Glyph=>Kind switch{1=>"\uE8FD",2=>"\uE720",_=>"\uE8A5"};
        internal string Category=>Kind switch{1=>"Tareas",2=>"Reuniones",_=>"Documentos"};
        internal string Date=>Changed is not {} day?"—":day.Date==DateTime.Today?"hoy":
            day.Date==DateTime.Today.AddDays(-1)?"ayer":day.ToString("dd MMM",CultureInfo.GetCultureInfo("es-PE"));
    }

    private void WorkspaceDashboard()
    {
        // Only the current profile. Browsing this page never indexes user folders or opens files.
        var desk=Profile.Desk;
        var entries=desk.Papers.Select(p=>new WorkspaceEntry(p.Title,p.Body,p.Changed,0))
            .Concat(desk.Meetings.Select(m=>new WorkspaceEntry(m.Title,m.Transcript,m.When,2)))
            .OrderByDescending(x=>x.Changed).ToList();
        var tasks=desk.Items.ToLookup(item=>item.ListId);
        foreach(var list in desk.Lists)
            entries.Add(new(list.Title,string.Join("\n",tasks[list.Id].Select(x=>
                (x.Done?"☑ ":"☐ ")+x.Title+(x.Due.Length==0?"":" · "+x.Due))),null,1));
        var bytes=entries.Sum(e=>(long)e.Bytes);
        static string Size(long n)=>n<1024?n+" B":n<1048576?$"{n/1024d:0.#} KB":$"{n/1048576d:0.#} MB";
        void Manage(int tab){localTab=tab;LegacyPage(WorkspacePage);}
        TextBlock Line(string value,double size=14,string tone="Ink",bool bold=false)
        {
            var t=Label(value,size,tone,bold);
            t.TextWrapping=TextWrapping.NoWrap;t.TextTrimming=TextTrimming.CharacterEllipsis;
            return t;
        }

        bool tiles=false;
        var search=FieldBox("","Buscar archivos por nombre");
        search.Margin=new(0);search.Height=39;search.Padding=new(38,6,12,6);
        search.Background=Brush("Surface");search.BorderBrush=Brush("Rim");search.BorderThickness=new(1);
        var hint=Line("Buscar archivos…",15,"Muted");hint.Margin=new(39,0,0,0);hint.IsHitTestVisible=false;
        var glass=Line("\uE721",16,"Muted");glass.FontFamily=icons;glass.Margin=new(14,0,0,0);glass.IsHitTestVisible=false;
        var field=new Grid{Width=312,Margin=new(0,0,14,0),Children={search,hint,glass}};
        var modes=new StackPanel{Orientation=Orientation.Horizontal};
        var switcher=new Border{Background=Brush("Surface"),BorderBrush=Brush("Line"),BorderThickness=new(1),
            Padding=new(3),CornerRadius=new(22),Child=modes};
        HeaderTools(new StackPanel{Orientation=Orientation.Horizontal,Children={field,switcher}});

        var measure=Line("",16);
        var state=Line("●  En este equipo",12,"Teal");
        var tag=new Border{Background=Brush("Active"),CornerRadius=new(18),Padding=new(10,5,10,5),Child=state};
        DockPanel.SetDock(tag,Dock.Right);
        var portion=new Border{CornerRadius=new(6),Background=Brush("Spectrum")};
        var track=new Grid{Height=12,Margin=new(0,13,0,0),Children={new Border{Background=Brush("Line"),CornerRadius=new(6)},portion}};
        track.ColumnDefinitions.Add(new());track.ColumnDefinitions.Add(new());Grid.SetColumnSpan(track.Children[0],2);
        Page.Children.Add(Surface(new StackPanel{Children={new DockPanel{Children={tag,measure}},track}},pad:23));

        var path=Line("",16,"Muted");
        var more=Btn("Más herramientas",()=>Manage(0),"Ghost");
        var add=Btn("+  Nuevo",()=>Manage(0));add.Tag="LensButton";
        DockPanel.SetDock(more,Dock.Right);DockPanel.SetDock(add,Dock.Right);
        Page.Children.Add(new DockPanel{Margin=new(0,15,0,15),Children={add,more,path}});
        var browser=new DockPanel{Height=438};
        var preview=new StackPanel();
        var detail=Surface(preview,true,0,22);
        Page.Children.Add(Columns(24,(1.7,Surface(browser,pad:21)),(1,detail)));
        WorkspaceEntry? selected=null;
        var rows=new Dictionary<WorkspaceEntry,Button>();

        void Inspect(WorkspaceEntry? item,bool expanded=false)
        {
            selected=item;
            foreach(var pair in rows)
            {
                pair.Value.Background=pair.Key==item?Brush("Inset"):Brushes.Transparent;
                pair.Value.BorderBrush=pair.Key==item?Brush("Teal"):Brush("Line");
                pair.Value.BorderThickness=pair.Key==item?new(4,0,0,0):new(0,0,0,1);
            }
            path.Text="Órbita    ›    Espacio local"+(item==null?"":"    ›    "+item.Category);
            preview.Children.Clear();
            if(item==null)
            {
                preview.Children.Add(Badge("\uE8B7",1,62));
                preview.Children.Add(Label("Selecciona un elemento para ver su contenido.",15,"Muted"));
                return;
            }
            if(expanded)
            {
                var body=FieldBox(item.Text,"Contenido",true);
                body.IsReadOnly=true;body.Height=350;
                preview.Children.Add(Line(item.Name,17,"Ink",true));
                preview.Children.Add(body);
                preview.Children.Add(Btn("Volver a la vista previa",()=>Inspect(item),"Ghost"));
                return;
            }
            var content=new StackPanel{Margin=new(16,24,16,16)};
            var glyph=Line(item.Glyph,26,"Teal");glyph.FontFamily=icons;glyph.Margin=new(0,0,0,14);
            content.Children.Add(glyph);
            if(item.Text.Length>0)content.Children.Add(new TextBlock{Text=item.Text.Limit(130),FontSize=10,
                TextWrapping=TextWrapping.Wrap,Foreground=Brush("Muted"),MaxHeight=96});
            else content.Children.Add(Line(item.Kind==1?"Sin tareas":"Sin contenido",12,"Muted"));
            var paper=new Grid{Width=138,Height=181,Margin=new(0,16,0,23),Children={
                new Border{CornerRadius=new(10),Background=Brush("SectionHead"),BorderBrush=Brush("Rim"),
                    BorderThickness=new(1),Child=content},
                new Border{Height=8,VerticalAlignment=VerticalAlignment.Top,CornerRadius=new(9,9,0,0),Background=Brush("Spectrum")}}};
            preview.Children.Add(paper);
            var title=Line(item.Name,18,"Ink",true);title.TextAlignment=TextAlignment.Center;title.ToolTip=item.Name;
            preview.Children.Add(title);
            var info=Line(Size(item.Bytes)+" · "+(item.Changed==null?item.Category:item.Date),14,"Muted");
            info.TextAlignment=TextAlignment.Center;info.Margin=new(0,5,0,15);preview.Children.Add(info);
            var open=Btn("Abrir",()=>Inspect(item,true));
            var copy=Btn("Guardar copia…",async ()=>{
                try{await ExportFile(item.Name,"txt",Encoding.UTF8.GetBytes(item.Text),CancellationToken.None);}
                catch(OperationCanceledException){}
                catch(Exception){Notice("No se pudo guardar la copia.",true);}
            });
            copy.ToolTip="Elige dónde guardar el texto sin cifrar para compartirlo.";
            var use=Btn(item.Text.Length==0?"Añadir contenido":"Usar en el asistente",()=>{
                if(item.Text.Length==0){Manage(item.Kind);return;}
                if(phase!=Phase.Idle||approval!=null){Notice("Termina la operación actual antes de adjuntar.",true);return;}
                if(references.Count>=Resource.Max){Notice("Ya tienes cuatro adjuntos.",true);return;}
                ShowPage("Asistente");SetMode(Mode.Agent);
                ShowAttachment(new Resource(item.Name,item.Text.Limit(15000)));
                if(item.Text.Length>15000)Notice("Se adjuntó un extracto de 15 000 caracteres.");
            },"Primary");
            copy.IsEnabled=item.Text.Length>0;
            foreach(var button in new[]{open,copy,use})
            {
                button.Margin=new(0,11,0,0);button.Height=38;button.Tag="LensButton";
                preview.Children.Add(button);
            }
        }

        Grid RowCells(UIElement first,UIElement second,UIElement third)
        {
            var grid=new Grid{Children={first,second,third}};
            foreach(double weight in new[]{2.4,1,.8})grid.ColumnDefinitions.Add(new(){Width=new(weight,GridUnitType.Star)});
            Grid.SetColumn(second,1);Grid.SetColumn(third,2);
            return grid;
        }
        void RefreshBrowser()
        {
            var term=TextUtil.Key(search.Text.Trim());
            var matches=entries.Where(x=>term.Length==0||TextUtil.Key(x.Name).Contains(term)).ToList();
            var visible=matches.Sum(x=>(long)x.Bytes);
            measure.Text=$"{Size(visible)} de {Size(bytes)} de texto local · {matches.Count} elementos";
            track.ColumnDefinitions[0].Width=new(visible,GridUnitType.Star);
            track.ColumnDefinitions[1].Width=new(Math.Max(0,bytes-visible)+(bytes==0?1:0),GridUnitType.Star);
            hint.Visibility=search.Text.Length==0?Visibility.Visible:Visibility.Collapsed;
            browser.Children.Clear();rows.Clear();
            if(!tiles)
            {
                var header=RowCells(Line("Nombre",14,"Muted"),Line("Modificado",14,"Muted"),Line("Tamaño",14,"Muted"));
                header.Margin=new(10,3,10,12);DockPanel.SetDock(header,Dock.Top);browser.Children.Add(header);
            }
            Panel list=tiles?new System.Windows.Controls.Primitives.UniformGrid{Columns=2}:new StackPanel();
            var view=new ScrollViewer{Content=list,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
            browser.Children.Add(view);
            if(matches.Count==0)list.Children.Add(Label(term==""?"Crea tu primer documento con «Nuevo».":"No hay coincidencias.",15,"Muted"));
            foreach(var entry in matches)
            {
                var mark=Line(entry.Glyph,23,"Teal");
                mark.FontFamily=icons;mark.Margin=new(0,0,12,0);
                if(!Options.Light&&!SystemParameters.HighContrast&&entry.Kind!=0)
                    mark.Foreground=OrbitGlyph.ColorBrush(entry.Kind==1?"#89C9FA":"#B29EFF");
                var name=Line(entry.Name,16);
                var row=Btn(entry.Name,()=>Inspect(entry),"Ghost");
                row.Content=tiles?new StackPanel{Children={mark,name,Line(Size(entry.Bytes),13,"Muted")}}:
                    RowCells(new DockPanel{Children={mark,name}},Line(entry.Date,14,"Muted"),Line(Size(entry.Bytes),14,"Muted"));
                row.Padding=new(10,4,10,4);row.Height=tiles?104:63;row.ToolTip=entry.Name;
                row.HorizontalContentAlignment=HorizontalAlignment.Stretch;
                list.Children.Add(row);rows[entry]=row;
            }
            Inspect(selected!=null&&matches.Contains(selected)?selected:matches.FirstOrDefault());
            foreach(Button b in modes.Children)
            {
                bool active=modes.Children.IndexOf(b)==(tiles?1:0);
                b.Background=active?Brush("Active"):Brushes.Transparent;
                b.Foreground=Brush(active?"Teal":"Muted");
            }
        }
        foreach(bool grid in new[]{false,true})
        {
            string label=grid?"Vista de cuadrícula":"Vista de lista";
            var mode=Btn(label,()=>{tiles=grid;RefreshBrowser();},"IconButton");
            mode.Content=grid?"\uE80A":"\uEA37";mode.ToolTip=label;mode.Width=40;mode.Height=31;
            modes.Children.Add(mode);
        }
        search.TextChanged+=(_,_)=>RefreshBrowser();
        RefreshBrowser();
    }
}
