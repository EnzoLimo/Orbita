using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Orbita;

internal partial class MainWindow
{
    private sealed record Lane(TextBlock State,TranslateTransform Pointer,Border Dot,Brush Tint)
    {
        internal bool Active;
    }
    private readonly List<Lane> lanes=[];
    private int teamEpoch;
    private int teamDone;
    private static void MovePointer(Lane lane,int i,bool active)
    {
        lane.Pointer.X=active?1:19;
        lane.Pointer.BeginAnimation(TranslateTransform.XProperty,active&&Motion.Enabled?
            new DoubleAnimation(1,19,TimeSpan.FromMilliseconds(860+i%4*100)){AutoReverse=true,RepeatBehavior=RepeatBehavior.Forever,EasingFunction=new SineEase{EasingMode=EasingMode.EaseInOut}}:null);
    }
    private void RefreshPointers()
    {
        for(int i=0;i<lanes.Count;i++)MovePointer(lanes[i],i,lanes[i].Active);
    }
    private Action<string> LiveWords(int index)
    {
        int epoch=teamEpoch,count=0;
        bool space=true;
        long tick=0;
        return delta=>{
            foreach(char c in delta)
            {
                if(space&&!char.IsWhiteSpace(c))count++;
                space=char.IsWhiteSpace(c);
            }
            long now=Environment.TickCount64;
            if(now-tick<180)return;
            tick=now;
            int total=count;
            Dispatcher.BeginInvoke(()=>{
                if(epoch!=teamEpoch||index>=lanes.Count||lanes[index].State.Text is "Listo" or "Sin respuesta")return;
                lanes[index].State.Text=total+" palabras";
            });
        };
    }
    private void TeamLabel()
    {
        TeamMode.Content=Options.TeamMode switch{1=>"✦  Equipo",2=>"Individual",_=>"✦  Auto"};
        TeamMode.ToolTip=Options.TeamMode switch{
            1=>"Repartir los encargos entre especialistas y reunir sus aportes. Pulsa para usar un solo modelo.",
            2=>"Una sola respuesta con el primer modelo. Pulsa para volver a automático.",
            _=>"Reparte encargos complejos cuando convenga. Hasta 5 consultas al usar un equipo automático. Pulsa para forzar el equipo."};
        MovieButton.IsEnabled=Options.TeamMode!=2;
    }
    private void TeamClick(object sender,RoutedEventArgs e)
    {
        if(work!=null||phase!=Phase.Idle)return;
        Options.TeamMode=(Options.TeamMode+1)%3;
        TeamLabel();Persist();
        Notice(Options.TeamMode switch{
            1=>"Equipo · 2 o 3 especialistas y una síntesis. Hasta 5 consultas por tarea.",
            2=>"Individual · solo se usará el primer modelo.",
            _=>"Auto · Órbita decide cuándo repartir la tarea."});
    }
    private void CloseTeam()
    {
        ++teamEpoch;
        TeamBoard.Visibility=Visibility.Collapsed;
        PlaceModes();
        foreach(var lane in lanes)lane.Pointer.BeginAnimation(TranslateTransform.XProperty,null);
        TeamRows.Children.Clear();MovieTimeline.Children.Clear();
        lanes.Clear();teamDone=0;
    }
    private Action<int,WorkerState> OpenTeam(string title,(string Name,string Job,string Model)[] tasks)
    {
        CloseTeam();
        if(tasks.Length<2||mode!=Mode.Agent)return (_,_)=>{};
        int epoch=teamEpoch;
        string[] colors=["#55E2CF","#C1A0FF","#FFBA73","#81C5FF","#F38BB5"];
        TeamTitle.Text=title;TeamCount.Text=$"0 de {tasks.Length} listos";
        TeamBoard.Visibility=Visibility.Visible;
        PlaceModes();
        foreach(var (name,job,model) in tasks)
        {
            var tint=new SolidColorBrush((Color)ColorConverter.ConvertFromString(colors[lanes.Count%colors.Length]));
            var grid=new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(55)});
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(104)});
            var translate=new TranslateTransform();
            var pointer=new System.Windows.Shapes.Path{
                Data=Geometry.Parse("M 1,1 L 24,12 L 14,15 L 10,25 Z"),Fill=tint,Stroke=Brush("Base"),StrokeThickness=1.3,
                HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Center,RenderTransform=translate};
            grid.Children.Add(pointer);
            var text=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
            var head=Label((lanes.Count+1).ToString("D2")+"   "+name,14,"Ink",true);
            head.Foreground=tint;
            var brief=Label(model+"   ·   "+job,12,"Muted");
            foreach(var line in new[]{head,brief})
            {
                line.TextWrapping=TextWrapping.NoWrap;line.TextTrimming=TextTrimming.CharacterEllipsis;line.ToolTip=line.Text;
                text.Children.Add(line);
            }
            Grid.SetColumn(text,1);grid.Children.Add(text);
            var state=Label("En espera",12,"Muted",true);
            state.HorizontalAlignment=HorizontalAlignment.Right;
            var dot=new Border{Background=Brush("Hover"),CornerRadius=new CornerRadius(6),Height=4,VerticalAlignment=VerticalAlignment.Bottom,Margin=new Thickness(24,0,0,0)};
            Grid.SetColumn(state,2);Grid.SetColumn(dot,2);
            grid.Children.Add(dot);grid.Children.Add(state);
            TeamRows.Children.Add(new Border{Background=Brush("Surface"),CornerRadius=new CornerRadius(11),Margin=new Thickness(0,0,0,6),Padding=new Thickness(15,9,15,9),Child=grid});
            lanes.Add(new(state,translate,dot,tint));
        }
        Motion.Enter(TeamBoard,y:8);
        Motion.StaggerItems(TeamRows);
        void Change(int i,WorkerState value)
        {
            if(!Dispatcher.CheckAccess()){Dispatcher.BeginInvoke(()=>Change(i,value));return;}
            if(epoch!=teamEpoch||i<0||i>=lanes.Count)return;
            var lane=lanes[i];
            bool active=lane.Active=value==WorkerState.Active;
            lane.State.Text=value switch{WorkerState.Active=>"Trabajando",WorkerState.Done=>"Listo",WorkerState.Failed=>"Sin respuesta",_=>"En espera"};
            lane.Dot.Background=lane.State.Foreground=value==WorkerState.Failed?Brush("Error"):lane.Tint;
            MovePointer(lane,i,active);
            if(value==WorkerState.Failed)Motion.Shake(lane.State);
            else Motion.Changed(lane.State);
            if(value==WorkerState.Done){teamDone++;Motion.Changed(TeamCount);}
            TeamCount.Text=$"{teamDone} de {tasks.Length} listos";
        }
        return Change;
    }
}
