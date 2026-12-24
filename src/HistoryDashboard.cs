using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Orbita;

internal partial class MainWindow
{
    private Button DashboardMore(string title,Action view)
    {
        var button=Btn("Más opciones de "+title,()=>LegacyPage(view),"IconButton");
        button.Content="\uE712";
        button.ToolTip="Más opciones de "+title;
        button.Margin=new Thickness(8,0,0,0);
        return button;
    }

    private TextBlock DashboardLine(string text,double size=15,string color="Ink",bool bold=false)
    {
        var line=Label(text,size,color,bold);
        line.TextWrapping=TextWrapping.NoWrap;
        line.TextTrimming=TextTrimming.CharacterEllipsis;
        return line;
    }

    private void HistoryDashboard()
    {
        var tools=new StackPanel{Orientation=Orientation.Horizontal};
        var field=new Grid{Width=278};
        var search=FieldBox(pageFilter,"Buscar en el historial");
        search.Margin=new Thickness(0);
        search.Padding=new Thickness(37,6,10,6);
        search.Height=40;
        field.Children.Add(search);
        var icon=Label("\uE721",15,"Muted");icon.FontFamily=icons;icon.Margin=new Thickness(14,0,0,0);
        icon.IsHitTestVisible=false;
        field.Children.Add(icon);
        var hint=Label("Buscar en el historial…",14,"Muted");
        hint.Margin=new Thickness(39,0,0,0);
        hint.IsHitTestVisible=false;
        field.Children.Add(hint);
        tools.Children.Add(field);
        tools.Children.Add(DashboardMore("historial",HistoryPage));
        HeaderTools(tools,HorizontalAlignment.Left);

        var list=new StackPanel();
        var preview=new DockPanel();
        var scroll=new ScrollViewer{Content=list,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
        var left=Surface(scroll,pad:12);
        var right=Surface(preview,true,pad:23);
        left.Height=right.Height=640;
        Page.Children.Add(Columns(24,(43,left),(54,right)));
        Button? current=null;
        void Select(Turn entry,Button button)
        {
            if(current!=null)
            {
                current.ClearValue(Control.BackgroundProperty);
                current.BorderThickness=new Thickness(0);
            }
            current=button;
            button.Background=Options.Light||SystemParameters.HighContrast?Brush("Active"):OrbitGlyph.ColorBrush("#1CFFFFFF");
            button.BorderBrush=Brush("Teal");
            button.BorderThickness=new Thickness(3,0,0,0);
            preview.Children.Clear();
            var title=DashboardLine(entry.Request,20,"Ink",true);
            title.ToolTip=entry.Request;
            var heading=new Border{Child=title,Padding=new Thickness(0,0,0,20),BorderThickness=new Thickness(0,0,0,1),BorderBrush=Brush("Line")};
            DockPanel.SetDock(heading,Dock.Top);
            preview.Children.Add(heading);
            var commands=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right};
            var actions=new Border{Child=commands,Padding=new Thickness(0,20,0,0),BorderThickness=new Thickness(0,1,0,0),BorderBrush=Brush("Line")};
            DockPanel.SetDock(actions,Dock.Bottom);
            preview.Children.Add(actions);
            var export=Btn("Exportar",async ()=>{
                if(phase!=Phase.Idle)return;
                try
                {
                    var bytes=Encoding.UTF8.GetBytes(entry.Request+"\r\n\r\n"+entry.Result);
                    await ExportFile("Conversación "+entry.When.ToString("yyyy-MM-dd HHmm"),"txt",bytes,CancellationToken.None,vault.Folder);
                    Notice("Conversación exportada.");
                }
                catch(OperationCanceledException){}
                catch(Exception ex){ReportError(ex);}
            },"Ghost");
            export.BorderThickness=new Thickness(1);
            export.BorderBrush=Brush("Line");
            var resume=Btn("Continuar",()=>{
                if(phase!=Phase.Idle)return;
                previous=entry.Request+"\n"+entry.Result;
                lastRequest=entry.Request;
                lastMode=Mode.Agent;
                lastTarget=null;
                ExportControls();
                RemoveAttachment(this,new RoutedEventArgs());
                draft=entry.Result;
                ShowPage("Asistente");
                SetMode(Mode.Agent);
                ShowResult(entry.Request,entry.Result);
                ComposerText.Focus();
            },"Primary");
            foreach(var action in new[]{export,resume})
            {
                action.Tag="LensButton";
                action.MinWidth=102;
                action.Height=41;
                action.FontSize=16;
                action.Margin=new Thickness(10,0,0,0);
                commands.Children.Add(action);
            }
            var messages=new StackPanel{Margin=new Thickness(0,24,0,18)};
            var mine=new Border{HorizontalAlignment=HorizontalAlignment.Right,CornerRadius=new CornerRadius(24,24,4,24),
                Padding=new Thickness(16,12,16,12),BorderThickness=new Thickness(1),Child=Label(entry.Request,16),
                Background=Options.Light||SystemParameters.HighContrast?Brush("Hover"):OrbitGlyph.ColorBrush("#43435C"),
                BorderBrush=Options.Light||SystemParameters.HighContrast?Brush("Line"):OrbitGlyph.ColorBrush("#696A88")};
            messages.Children.Add(mine);
            var response=new DockPanel{Margin=new Thickness(0,23,0,0),HorizontalAlignment=HorizontalAlignment.Left};
            response.Children.Add(new Border{Width=34,Height=34,CornerRadius=new CornerRadius(17),Background=Brush("Hover"),
                VerticalAlignment=VerticalAlignment.Top,Margin=new Thickness(0,3,9,0),Child=new OrbitGlyph{Compact=true,Light=Options.Light,Margin=new Thickness(5)}});
            response.Children.Add(new Border{CornerRadius=new CornerRadius(23,23,23,4),Padding=new Thickness(16,12,16,12),
                BorderThickness=new Thickness(2,0,0,0),BorderBrush=Brush(entry.Failed?"Error":"Teal"),
                Background=Options.Light||SystemParameters.HighContrast?Brush("Active"):OrbitGlyph.ColorBrush("#334D5A"),
                Child=Label(entry.Result,16)});
            messages.Children.Add(response);
            preview.Children.Add(new ScrollViewer{Content=messages,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled});
        }
        void FilterHistory()
        {
            pageFilter=search.Text;
            hint.Visibility=pageFilter.Length==0?Visibility.Visible:Visibility.Collapsed;
            list.Children.Clear();
            preview.Children.Clear();
            current=null;
            var term=TextUtil.Key(pageFilter);
            string group="";
            var today=DateTime.Today;
            int count=0;
            foreach(var entry in Profile.History.Where(t=>term.Length==0||TextUtil.Key(t.Request+" "+t.Result+" "+t.Kind).Contains(term)))
            {
                var date=entry.When.Date;
                var day=date==today?"Hoy":date==today.AddDays(-1)?"Ayer":date>=today.AddDays(-6)?"Últimos 7 días":date.ToString("MMMM yyyy",CultureInfo.GetCultureInfo("es-PE"));
                if(group!=day)
                {
                    group=day;
                    var header=Label(day,14,"Muted",true);
                    header.Margin=new Thickness(12,count==0?10:20,0,8);
                    list.Children.Add(header);
                }
                var item=new DockPanel();
                var badge=Badge("\uE8BD",count++%3,40);
                badge.Margin=new Thickness(0,0,12,0);
                item.Children.Add(badge);
                var stamp=Label(entry.When.ToString(date>=today.AddDays(-1)?"HH:mm":"dd/MM"),13,"Muted");
                stamp.Margin=new Thickness(9,0,0,0);
                DockPanel.SetDock(stamp,Dock.Right);
                item.Children.Add(stamp);
                var body=new StackPanel();
                body.Children.Add(DashboardLine(entry.Request,16,"Ink",true));
                var sub=DashboardLine(entry.Kind+(entry.Destination==""?"":" · "+entry.Destination),14,"Muted");
                sub.Margin=new Thickness(0,4,0,0);
                body.Children.Add(sub);
                item.Children.Add(body);
                var button=new Button{Content=item,Height=77,Padding=new Thickness(12,8,12,8),
                    HorizontalContentAlignment=HorizontalAlignment.Stretch,Style=(Style)FindResource("Ghost")};
                AutomationProperties.SetName(button,entry.Request.Limit(120));
                button.Click+=(_,_)=>Select(entry,button);
                list.Children.Add(button);
                if(current==null)Select(entry,button);
            }
            scroll.ScrollToTop();
            if(current!=null)return;
            var description=Label(term==""?"Tu historial está vacío":"Sin coincidencias",16,"Muted");
            description.Margin=new Thickness(14,15,14,0);
            list.Children.Add(description);
            var empty=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
            var prompt=Label(term!=""?"Prueba con otra palabra.":Options.SaveHistory?"Tus conversaciones aparecerán aquí.":"El historial está desactivado.",17,"Muted");
            prompt.TextAlignment=TextAlignment.Center;
            empty.Children.Add(prompt);
            var go=term!=""?Btn("Borrar búsqueda",search.Clear,"Ghost"):Btn("Ir al asistente",()=>ShowPage("Asistente"),"Primary");
            go.Margin=new Thickness(0,16,0,0);
            go.HorizontalAlignment=HorizontalAlignment.Center;
            empty.Children.Add(go);
            preview.Children.Add(empty);
        }
        search.TextChanged+=(_,_)=>FilterHistory();
        FilterHistory();
    }

    private void StatsDashboard()
    {
        var periods=new StackPanel{Orientation=Orientation.Horizontal};
        var selector=new Border{Child=periods,Background=Brush("Inset"),CornerRadius=new CornerRadius(23),
            Padding=new Thickness(4),BorderBrush=Brush("Line"),BorderThickness=new Thickness(1)};
        var tools=new StackPanel{Orientation=Orientation.Horizontal};
        tools.Children.Add(selector);
        tools.Children.Add(DashboardMore("actividad",StatsPage));
        HeaderTools(tools,HorizontalAlignment.Center);
        var buttons=new List<(Button Button,int Days)>();
        foreach(var span in new[]{1,7,30})
        {
            var button=Btn(span==1?"Hoy":span+" días",()=>RenderPeriod(span),"Ghost");
            button.Tag="LensButton";
            button.Padding=new Thickness(15,5,15,5);
            button.MinWidth=78;
            periods.Children.Add(button);
            buttons.Add((button,span));
        }
        Border MetricTile(string title,string value,string glyph,int tint)
        {
            var body=new StackPanel();
            var badge=Badge(glyph,tint,40);
            badge.HorizontalAlignment=HorizontalAlignment.Left;
            body.Children.Add(badge);
            var caption=DashboardLine(title,14,"Muted");
            caption.Margin=new Thickness(0,13,0,2);
            body.Children.Add(caption);
            body.Children.Add(DashboardLine(value,31,"Ink",true));
            return Surface(body,false,tint,18);
        }
        void RenderPeriod(int span)
        {
            foreach(var (button,days) in buttons)
            {
                button.Style=(Style)FindResource(span==days?"Primary":"Ghost");
                AutomationProperties.SetItemStatus(button,span==days?"Seleccionado":"");
            }
            Page.Children.Clear();
            var end=DateTime.Today;
            var start=end.AddDays(1-span);
            var records=Profile.Stats.Where(x=>x.Day>=start&&x.Day<end.AddDays(1)).ToArray();
            var duration=TimeSpan.FromSeconds(records.Sum(x=>x.Seconds));
            string time=duration.TotalHours>=1?$"{(int)duration.TotalHours} h {duration.Minutes} min":$"{duration.Minutes} min {duration.Seconds} s";
            Page.Children.Add(Columns(18,(1,MetricTile("Interacciones",records.Sum(x=>x.Turns).ToString("N0"),"\uE8BD",0)),
                (1,MetricTile("Tiempo de dictado",time,"\uE823",1)),(1,MetricTile("Palabras dictadas",records.Sum(x=>x.Words).ToString("N0"),"\uE720",2))));
            var graph=new StackPanel();
            graph.Children.Add(Label("Interacciones por día",18,"Ink",true));
            int[] values=Enumerable.Range(0,span).Select(i=>records.Where(r=>r.Day.Date==start.AddDays(i)).Sum(r=>r.Turns)).ToArray();
            graph.Children.Add(DailyChart(start,values));
            var graphCard=Surface(graph,true,pad:17);
            graphCard.Margin=new Thickness(0,18,0,18);
            Page.Children.Add(graphCard);
            var recent=new StackPanel();
            var heading=Label("Actividad reciente",18,"Ink",true);
            heading.Margin=new Thickness(0,0,0,7);
            recent.Children.Add(heading);
            foreach(var row in Profile.History.Where(x=>x.When>=start&&x.When<end.AddDays(1)).Take(8))
            {
                var line=new DockPanel{Height=42};
                var mark=Badge(row.Kind switch {"Dictado"=>"\uE720","Ver pantalla"=>"\uE7F4","Guía"=>"\uE81D",_=>"\uE8BD"},row.Failed?3:row.Kind=="Dictado"?1:row.Kind=="Guía"?2:0,29);
                mark.Margin=new Thickness(0,0,10,0);
                line.Children.Add(mark);
                var stamp=Label(TextUtil.PhraseTime(row.When),13,"Muted");
                stamp.Margin=new Thickness(10,0,0,0);
                DockPanel.SetDock(stamp,Dock.Right);
                line.Children.Add(stamp);
                line.Children.Add(DashboardLine(row.Request,14,row.Failed?"Error":"Ink"));
                recent.Children.Add(new Border{Child=line,BorderThickness=new Thickness(0,0,0,1),BorderBrush=Brush("Line")});
            }
            if(recent.Children.Count==1)recent.Children.Add(Label("Sin actividad guardada en este periodo.",14,"Muted"));
            Page.Children.Add(Surface(recent,pad:18));
        }
        RenderPeriod(7);
    }

    private Canvas DailyChart(DateTime start,int[] values)
    {
        var chart=new Canvas{Height=201,ClipToBounds=true,Margin=new Thickness(0,5,0,0)};
        var culture=CultureInfo.GetCultureInfo("es-PE");
        var high=values.Max();
        var interval=Math.Max(1,(int)Math.Ceiling(high/4.0));
        AutomationProperties.SetName(chart,string.Join(", ",values.Select((n,i)=>start.AddDays(i).ToString("dd MMM",culture)+" "+n)));
        void Put(UIElement element,double x,double y)
        {
            Canvas.SetLeft(element,x);
            Canvas.SetTop(element,y);
            chart.Children.Add(element);
        }
        void Caption(string label,double x,double y)
        {
            var caption=Label(label,12,"Muted");
            caption.Width=42;
            caption.TextAlignment=TextAlignment.Center;
            Put(caption,x-21,y);
        }
        chart.SizeChanged+=(_,_)=>{
            chart.Children.Clear();
            double left=38, width=chart.ActualWidth-left-18;
            if(width<80)return;
            const double bottom=169,height=135;
            for(int tick=0;tick<=4;tick++)
            {
                double y=bottom-tick*height/4;
                Put(new Line{Stroke=Brush("Line"),X2=width,Y2=0},left,y);
                Caption((interval*tick).ToString(),15,y-9);
            }
            Point P(int i)=>new(left+width*(values.Length==1?.5:i/(values.Length-1d)),bottom-height*values[i]/(4d*interval));
            var accent=Brush("Teal");
            if(values.Length>1)
            {
                var line=new PathFigure{StartPoint=P(0)};
                for(int i=1;i<values.Length;i++)
                {
                    Point prev=P(i-1),next=P(i);
                    double mid=(prev.X+next.X)/2;
                    line.Segments.Add(new BezierSegment(new Point(mid,prev.Y),new Point(mid,next.Y),next,true));
                }
                var area=line.Clone();
                area.Segments.Add(new LineSegment(new Point(left+width,bottom),false));
                area.Segments.Add(new LineSegment(new Point(left,bottom),false));
                area.IsClosed=true;
                var fill=new LinearGradientBrush(Color.FromArgb(106,125,245,214),Colors.Transparent,90);
                if(high>0&&!SystemParameters.HighContrast)Put(new System.Windows.Shapes.Path{Data=new PathGeometry(new[]{area}),Fill=fill},0,0);
                Put(new System.Windows.Shapes.Path{Data=new PathGeometry(new[]{line}),Stroke=accent,StrokeThickness=3,StrokeEndLineCap=PenLineCap.Round},0,0);
            }
            int peak=Array.IndexOf(values,high);
            var top=P(peak);
            if(high>0||values.Length==1)
            {
                Put(new Line{Stroke=accent,Y2=bottom-top.Y,StrokeDashArray=new DoubleCollection{3,3}},top.X,top.Y);
                Put(new Ellipse{Fill=accent,Width=26,Height=26,Opacity=.2},top.X-13,top.Y-13);
                Put(new Ellipse{Fill=accent,Width=12,Height=12},top.X-6,top.Y-6);
                var tag=Label(high.ToString(),13,"Base",true);
                tag.TextAlignment=TextAlignment.Center;
                Put(new Border{Child=tag,Background=accent,MinWidth=38,Padding=new Thickness(6,3,6,3),CornerRadius=new CornerRadius(16)},
                    Math.Min(top.X-19,chart.ActualWidth-53),top.Y-34);
            }
            int last=-1;
            for(int i=0;i<values.Length;i++)
            {
                var point=P(i);
                var day=start.AddDays(i);
                if(last<0||point.X-P(last).X>=Math.Max(50,width/6-.1))
                {
                    Caption(day.ToString(values.Length>7?"dd":"ddd",culture).TrimEnd('.'),point.X,180);
                    last=i;
                }
                Put(new Ellipse{Width=20,Height=20,Fill=Brushes.Transparent,ToolTip=day.ToString("dd MMM",culture)+" · "+values[i]},point.X-10,point.Y-10);
            }
        };
        return chart;
    }

    private void AlarmDashboard()
    {
        var content=new StackPanel{MaxWidth=760};
        Page.Children.Add(content);
        var editor=new StackPanel{Visibility=Visibility.Collapsed,Margin=new Thickness(0,0,0,16)};
        var field=FieldBox("","Recordatorio en lenguaje natural");
        Form("Por ejemplo, «Recuérdame en 20 minutos revisar el horno»",field,"Crear",async value=>{
            if(!Options.Scheduling){Notice("Activa los recordatorios en Agente.",true);return;}
            var alarm=Scheduling.Parse(value,DateTime.Now,Options.Personal.Zone);
            if(alarm==null){Notice("Incluye un texto y una hora o intervalo.",true);return;}
            if(!await ConfirmChange("Programar aviso",alarm.Text+"\n"+alarm.Due.ToString("g")+(alarm.Minutes>0?$" · cada {alarm.Minutes} min":"")))return;
            Profile.Alarms.Add(alarm);
            Refresh();
        },editor);
        content.Children.Add(editor);
        void CreateAlarm()
        {
            if(!Options.Scheduling){ShowPage("Agente");Notice("Activa los recordatorios para programar un aviso.");return;}
            editor.Visibility=Visibility.Visible;
            PageScroll.ScrollToTop();
            field.Focus();
        }
        var tools=new StackPanel{Orientation=Orientation.Horizontal};
        var add=Btn("Nuevo recordatorio",CreateAlarm,"Primary");
        add.Content=IconLabel("\uE710","Nuevo recordatorio");
        add.Tag="LensButton";
        tools.Children.Add(add);
        tools.Children.Add(DashboardMore("recordatorios",AlarmPage));
        HeaderTools(tools);
        var all=Profile.Alarms.OrderBy(a=>a.Fired).ThenBy(a=>a.Due).ToArray();
        var next=Options.Scheduling?all.FirstOrDefault(a=>!a.Paused&&!a.Fired):null;
        var summary=new DockPanel{MinHeight=54};
        var bell=Badge("\uEA8F",0,48);
        bell.Margin=new Thickness(0,0,15,0);
        summary.Children.Add(bell);
        if(next!=null)
        {
            var time=Label(next.Due.ToString("HH:mm"),31,"Teal",true);
            time.Margin=new Thickness(12,0,0,0);
            DockPanel.SetDock(time,Dock.Right);
            summary.Children.Add(time);
        }
        var text=DashboardLine(!Options.Scheduling?"Recordatorios desactivados":next==null?"Sin avisos pendientes":"Próximo · "+next.Text,22,"Ink",true);
        if(next!=null)text.ToolTip=next.Text+"\n"+next.Due.ToString("g");
        summary.Children.Add(text);
        var banner=Surface(summary,true);
        banner.Margin=new Thickness(0,0,0,4);
        content.Children.Add(banner);
        if(all.Length==0)
        {
            var description=Label("Programa un aviso único o recurrente. Las tareas requieren revisión.",15,"Muted");
            description.TextAlignment=TextAlignment.Center;
            description.Margin=new Thickness(0,24,0,0);
            content.Children.Add(description);
            return;
        }
        var today=DateTime.Today;
        var culture=CultureInfo.GetCultureInfo("es-PE");
        string group="";
        int index=0;
        foreach(var alarm in all)
        {
            var date=alarm.Due.Date;
            string title=alarm.Fired?"Entregados":date==today?"Hoy":date==today.AddDays(1)?"Mañana":date.ToString("dddd dd MMM yyyy",culture);
            if(title!=group)
            {
                group=title;
                var heading=Label(group,17,"Ink",true);
                heading.Margin=new Thickness(0,24,0,10);
                content.Children.Add(heading);
            }
            bool enabled=!alarm.Paused&&!alarm.Fired;
            var row=new DockPanel{MinHeight=49};
            var toggle=Toggle(enabled,active=>{
                int i=Profile.Alarms.FindIndex(a=>a.Id==alarm.Id);
                if(i<0||Profile.Alarms[i]!=alarm){ShowPage(section);Notice("El aviso cambió. Revisa su estado.");return;}
                Profile.Alarms[i]=alarm with{Paused=!active,Fired=false};
                Refresh();
            },"Activar "+alarm.Text);
            toggle.VerticalAlignment=VerticalAlignment.Center;
            toggle.Margin=new Thickness(20,0,0,0);
            toggle.IsEnabled=Options.Scheduling;
            DockPanel.SetDock(toggle,Dock.Right);
            row.Children.Add(toggle);
            var stamp=Label(alarm.Due.ToString(alarm.Fired?"dd MMM · HH:mm":"HH:mm",culture),16,enabled?"Ink":"Muted",true);
            stamp.Margin=new Thickness(10,0,0,0);
            DockPanel.SetDock(stamp,Dock.Right);
            row.Children.Add(stamp);
            int tint=index++%3;
            var badge=Badge("\uE823",tint,39);
            badge.Margin=new Thickness(0,0,14,0);
            row.Children.Add(badge);
            var info=new StackPanel{VerticalAlignment=VerticalAlignment.Center,ToolTip=alarm.Text};
            info.Children.Add(DashboardLine(alarm.Text,16,enabled?"Ink":"Muted",true));
            string frequency=alarm.Minutes switch
            {
                0=>"Una vez",60=>"Cada hora",1440=>"Cada día",10080=>"Cada semana",
                var n when n%1440==0=>$"Cada {n/1440} días",
                var n when n%60==0=>$"Cada {n/60} horas",
                var n=>$"Cada {n} min"
            };
            info.Children.Add(DashboardLine((alarm.IsAction?"Tarea · ":"")+frequency,14,"Muted"));
            row.Children.Add(info);
            var card=Surface(row,false,tint,13);
            card.Padding=new Thickness(17,12,17,12);
            card.Margin=new Thickness(0,0,0,13);
            if(!enabled||!Options.Scheduling)card.Opacity=.73;
            content.Children.Add(card);
        }
    }
}
