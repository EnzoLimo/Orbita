using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Automation;

namespace Orbita;
internal partial class MainWindow
{
    private Popup? picker;
    private void ModelsWheel(object sender,MouseWheelEventArgs e)
    {
        ModelScroll.ScrollToHorizontalOffset(ModelScroll.HorizontalOffset-e.Delta);
        e.Handled=true;
    }
    private void ChainClick(object sender,RoutedEventArgs e)
    {
        Options.ChainModels=!Options.ChainModels;
        Persist();DrawModels();
    }
    private void DropModel(int index)
    {
        if(Options.Models.Count>1)Options.Models.RemoveAt(index);
        DrawModels();Persist();
    }
    private void ChooseModel(int index,string id)
    {
        if(index<0)Options.Models.Add(new(id));
        else Options.Models[index]=Options.Models[index] with {Id=id};
        if(id!="auto")
        {
            Options.RecentModels.Remove(id);
            Options.RecentModels.Insert(0,id);
            Options.RecentModels=Options.RecentModels.Take(5).ToList();
        }
        Persist();DrawModels();
        Motion.Enter(ModelRows,y:4,ms:Transitions.Quick);
        if(index<0){ModelScroll.UpdateLayout();ModelScroll.ScrollToRightEnd();}
    }
    private void DrawModels()
    {
        if(ModelRows==null)return;
        if(liveVoice!=null)VoiceControls();
        if(picker!=null)picker.IsOpen=false;
        ModelRows.Children.Clear();
        if(Options.Models.Count==0)Options.Models.Add(new());
        bool multi=Options.Models.Count>1;
        ChainMode.Visibility=multi?Visibility.Visible:Visibility.Collapsed;
        ChainMode.Content=Options.ChainModels?"⇢ Por etapas":"∥ Paralelo";
        ChainMode.ToolTip=Options.ChainModels?"Cada modelo recibe el resultado anterior. Pulsa para cambiar a paralelo.":"Cada modelo responde por separado. Pulsa para cambiar a etapas.";
        for(int n=0;n<Options.Models.Count;n++)
        {
            int index=n;
            var slot=Options.Models[index];
            var text=Pretty(slot.Id);
            if(slot.Role!="General")text+=" · "+slot.Role;
            else if(!multi&&slot.Id.StartsWith("GPT:"))text+=" · "+(slot.Effort=="high"?"Alto":slot.Effort=="medium"?"Medio":"Bajo");
            var b=Btn(text+"  ⌄",()=>OpenPicker(index),"Ghost");
            b.ToolTip=text+" · Cambiar modelo, función o razonamiento";
            b.FontSize=13;b.Padding=new Thickness(8,5,8,5);
            b.MaxWidth=multi?194:290;
            b.VerticalAlignment=VerticalAlignment.Center;
            ModelRows.Children.Add(b);
            if(multi)
            {
                var x=Btn("×",()=>DropModel(index),"Ghost");
                x.ToolTip="Quitar "+text;x.Padding=new Thickness(3,4,5,4);
                ModelRows.Children.Add(x);
            }
        }
    }
    private void AddModelClick(object sender,RoutedEventArgs e)=>OpenPicker(-1);
    private void OpenPicker(int index)
    {
        if(picker!=null)picker.IsOpen=false;
        var popup=new Popup{PlacementTarget=ModelBar,Placement=PlacementMode.Top,StaysOpen=false,AllowsTransparency=true,VerticalOffset=-5};
        picker=popup;
        var menu=BuildPicker(index,()=>popup.IsOpen=false);
        menu.Width=366;menu.Height=Math.Min(454,SystemParameters.WorkArea.Height-58);
        popup.Child=menu;
        popup.Opened+=(_,_)=>Motion.Menu(menu,true);
        popup.HorizontalOffset=Math.Max(0,ModelBar.ActualWidth-menu.Width);
        popup.Closed+=(_,_)=>{if(picker==popup)picker=null;};
        popup.IsOpen=true;
    }
    private FrameworkElement BuildPicker(int index,Action close)
    {
        var root=new DockPanel{Margin=new Thickness(10)};
        var shell=new Border{Background=Brush("Side"),CornerRadius=new CornerRadius(15),BorderBrush=Brush("Line"),BorderThickness=new Thickness(1),Child=root};
        var slot=index>=0?Options.Models[index]:new ModelSlot();
        var search=FieldBox("","Buscar modelos");
        search.CaretBrush=Brush("Teal");
        search.Background=Brush("Surface");search.Foreground=Brush("Ink");
        search.Padding=new Thickness(9,6,9,6);search.Margin=new Thickness(0,0,0,5);
        var input=new Grid();input.Children.Add(search);
        var hint=Label(index<0?"＋  Busca un modelo para añadir":"Buscar modelos o proveedores",13,"Muted");
        hint.Margin=new Thickness(12,0,0,5);hint.IsHitTestVisible=false;input.Children.Add(hint);
        DockPanel.SetDock(input,Dock.Top);root.Children.Add(input);
        var footer=new StackPanel();
        DockPanel.SetDock(footer,Dock.Bottom);root.Children.Add(footer);
        var area=new StackPanel();
        var scroll=new ScrollViewer{Content=area,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
        root.Children.Add(scroll);
        Button Small(string name,Action action,bool selected=false)
        {
            var b=Btn(name,action,"Ghost");
            b.FontSize=13;b.Padding=new Thickness(8,5,8,5);b.Margin=new Thickness(1);
            b.Foreground=Brush(selected?"Teal":"Ink");
            if(selected)b.Background=Brush("Active");
            return b;
        }
        void Caption(string text)
        {
            var label=Label(text,12,"Muted",true);label.Margin=new Thickness(9,9,0,4);area.Children.Add(label);
        }
        var visible=new List<(Button button,string id)>();
        int cursor=-1;
        void Select(string id){close();ChooseModel(index,id);}
        void Fill()
        {
            cursor=-1;visible.Clear();area.Children.Clear();
            string q=TextUtil.Key(search.Text).Replace("-"," ");
            var remaining=Available().Distinct().Where(id=>TextUtil.Key(Pretty(id)+" "+id+" "+(id.StartsWith("GPT:")?"OpenAI ChatGPT":id.StartsWith("Anthropic:")?"Claude":id.StartsWith("Google:")?"Gemini":"")).Replace("-"," ").Contains(q)).ToList();
            void Group(string label,IEnumerable<string> source)
            {
                var group=source.Where(remaining.Contains).Distinct().ToArray();
                if(group.Length==0)return;
                if(label!="")Caption(label);
                foreach(var id in group)
                {
                    remaining.Remove(id);
                    bool active=index>=0&&slot.Id==id;
                    var line=new DockPanel();
                    if(id!="auto")
                    {
                        bool star=Options.FavoriteModels.Contains(id);
                        var pin=Small(star?"★":"☆",()=>{
                            if(!Options.FavoriteModels.Remove(id))Options.FavoriteModels.Insert(0,id);
                            Persist();Fill();search.Focus();
                        });
                        pin.ToolTip=star?"Quitar favorito":"Añadir a favoritos";
                        pin.Foreground=Brush(star?"Teal":"Muted");
                        DockPanel.SetDock(pin,Dock.Right);line.Children.Add(pin);
                    }
                    var b=Small(Pretty(id),()=>Select(id),active);
                    b.HorizontalContentAlignment=HorizontalAlignment.Stretch;
                    var row=new DockPanel();
                    var check=Label(active?"✓":id=="auto"?"✦":"",15,"Teal",true);
                    DockPanel.SetDock(check,Dock.Right);row.Children.Add(check);
                    var title=Label(Pretty(id),14,active?"Teal":"Ink",active);
                    title.TextWrapping=TextWrapping.NoWrap;title.TextTrimming=TextTrimming.CharacterEllipsis;
                    row.Children.Add(title);b.Content=row;
                    b.ToolTip=id=="auto"?"Elige según la tarea y las reglas de Modelos":Pretty(id);
                    line.Children.Add(b);
                    area.Children.Add(line);visible.Add((b,id));
                }
            }
            Group("",["auto"]);
            Group("Favoritos",Options.FavoriteModels);
            Group("Recientes",Options.RecentModels.Take(3));
            Group("OpenAI · ChatGPT",remaining.Where(x=>x.StartsWith("GPT:")));
            Group("Google · modelo de la web",remaining.Where(x=>x==GeminiWeb.Id));
            Group("Claude Code",remaining.Where(x=>x.StartsWith("Anthropic:")));
            foreach(var api in apis.Where(x=>x.Enabled))
            {
                var matches=remaining.Where(x=>x.StartsWith(api.Prefix)).ToArray();
                Group(api.Display+" · API",matches.Take(70));
                if(matches.Length>70)Caption("Busca para filtrar "+matches.Length+" modelos");
            }

            if(visible.Count==0)Caption("Sin coincidencias. Revisa las conexiones.");
            scroll.ScrollToTop();
        }
        if(index>=0)
        {
            if(slot.Id=="auto"||slot.Id.StartsWith("GPT:"))
            {
                var levels=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(6,5,0,1)};
                levels.Children.Add(Label("Razonamiento GPT   ",12,"Muted"));
                foreach(var level in new[]{("low","Bajo"),("medium","Medio"),("high","Alto")})
                    levels.Children.Add(Small(level.Item2,()=>{
                        Options.Models[index]=slot with{Effort=level.Item1};close();Persist();DrawModels();
                    },slot.Effort==level.Item1));
                footer.Children.Add(levels);
            }
            var options=new DockPanel();
            var config=Small("Conexiones",()=>{close();ShowPage("Modelos");});
            DockPanel.SetDock(config,Dock.Right);options.Children.Add(config);
            var role=Small("Función   ·   "+slot.Role+"    ›",()=>{
                area.Children.Clear();visible.Clear();cursor=-1;
                Caption("Función de "+Pretty(slot.Id));
                foreach(string name in roles)
                {
                    var item=Small(name,()=>{
                        Options.Models[index]=slot with{Role=name};close();Persist();DrawModels();
                    },slot.Role==name);
                    item.HorizontalContentAlignment=HorizontalAlignment.Left;area.Children.Add(item);
                }
                area.Children.Add(Small("‹  Volver al catálogo",Fill));scroll.ScrollToTop();
            });
            role.HorizontalContentAlignment=HorizontalAlignment.Left;
            options.Children.Add(role);footer.Children.Add(options);
        }
        else footer.Children.Add(Small("Conectar otro proveedor",()=>{close();ShowPage("Modelos");}));
        search.TextChanged+=(_,_)=>{hint.Visibility=search.Text.Length==0?Visibility.Visible:Visibility.Collapsed;Fill();};
        shell.PreviewKeyDown+=(_,e)=>{
            if(e.Key==Key.Escape){close();e.Handled=true;return;}
            if(visible.Count==0)return;
            if(e.Key==Key.Enter&&search.IsKeyboardFocused){Select(visible[Math.Max(cursor,0)].id);e.Handled=true;return;}
            if(e.Key is not (Key.Up or Key.Down))return;
            if(cursor>=0)visible[cursor].button.Background=Brush(slot.Id==visible[cursor].id?"Active":"Side");
            cursor=Math.Clamp(cursor+(e.Key==Key.Up?-1:1),0,visible.Count-1);
            visible[cursor].button.Background=Brush("Hover");
            visible[cursor].button.BringIntoView();e.Handled=true;
        };
        shell.Loaded+=(_,_)=>search.Focus();
        Fill();
        return shell;
    }
}

