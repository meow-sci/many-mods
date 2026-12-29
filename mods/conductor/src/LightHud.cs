using Brutal.ImGuiApi;
using Brutal.Numerics;
using KSA;
using MeowSci.ConductorLib;
using static MeowSci.Conductor.HudStyle;

namespace MeowSci.Conductor;

internal sealed class LightHud : VehicleHud<LightModule>
{
    private struct Group
    {
        internal int First, Count;
        internal string Name;
    }

    private readonly Dictionary<PowerConsumer,int> _switches = new();
    private Group[] _rows = [];
    private (LightModule Light, PowerConsumer? Power, int Next)[] _members = [];
    private int _length, _picker = -1;
    private bool _open, _refresh;
    private int _master;
    internal float ToggleY;
    internal int Count { get; private set; }
    internal bool Picking { get; private set; }
    internal float2 PickerTarget;
    internal float SwatchOffset => 1.55f*Em;
    internal int GroupOf(int index) => index < _length ? Groups![index] : -1;

    // The circuit, not the template id, identifies a bank of lamps. Independent
    // fill lights have no circuit. Reuse the membership lists until wiring changes.
    protected override int Prepare(Span<LightModule> modules)
    {
        bool changed = _length != modules.Length;
        for (int i=0; !changed && i<modules.Length; i++)
            changed = _members[i].Light != modules[i] || _members[i].Power != LightControls.Circuit(modules[i]);
        if (!changed) return Count;
        _refresh = true;
        _picker = -1;
        _open = Picking = false;
        _switches.Clear();
        Array.Clear(_members,0,_length);
        Array.Clear(_rows,0,Count);
        Count = 0;
        _length = modules.Length;
        if (_members.Length < _length)
        {
            _members = new (LightModule,PowerConsumer?,int)[_length];
            _rows = new Group[_length];
            Groups = new int[_length];
        }
        for (int i=0; i<_length; i++)
        {
            var light = modules[i];
            var power = LightControls.Circuit(light);
            if (power == null || !_switches.TryGetValue(power,out int row))
            {
                row = Count++;
                if (power != null) _switches.Add(power,row);
                var part = (power?.Parent ?? light.Parent).FullPart;
                string name = part.DisplayName;
                if (light.Template.DisableInIva)
                    name = light.TemplateId switch { "Right" => "Right fill light", "Left" => "Left fill light", _ => "Fill light" };
                else if (name.Contains('_') || name.Length > 22)
                    name = light.Template.Type == LightModule.TemplateData.LightType.Spot ? "Spotlight" : "Point light";
                _rows[row] = new Group { First = -1, Name = name };
            }
            Groups![i] = row;
            ref var group = ref _rows[row];
            _members[i] = (light,power,group.First);
            group.First = i;
            group.Count++;
        }
        return Count;
    }

    protected override int First(int row) => _rows[row].First;
    protected override bool Active(LightModule light) => LightControls.On(light);
    protected override void Reset(Vehicle v, LightModule light) => LightControls.Reset(v,light);

    private void ResetGroup(Vehicle v, int row)
    {
        for (int i=First(row); i>=0; i=_members[i].Next) Reset(v,_members[i].Light);
    }

    protected override void ResetPanel(Vehicle v, Span<LightModule> modules)
    {
        LightControls.SetMaster(v,Brightness.Default);
        base.ResetPanel(v,modules);
    }

    protected override void DrawMaster(ImDrawListPtr d, Vehicle v, float2 at, float height, float em, float2 viewport, bool interactive)
    {
        bool control = v.IsControllable;
        if (_refresh && control)
        {
            LightControls.ApplyMaster(v);
            _refresh = false;
        }
        _master = LightControls.Master(v);
        int active = 0;
        for (int i=0; i<Count; ++i)
            if (Active(_members[First(i)].Light)) ++active;

        var size = new float2(3.65f*em,height);
        float x = at.X+size.X*.5f;
        float unit = Math.Min(em,height/7);
        d.AddRectFilled(at,at+size,Tile,.2f*em);
        Text(d,new float2(x,at.Y+.79f*unit),.93f*unit,control ? Ink : Dim,"ALL"u8,3*em);

        var center = new float2(x,at.Y+2.25f*unit);
        ToggleY = center.Y-viewport.Y;
        var half = new float2(1.48f*em,.78f*unit);
        bool hot = false;
        if (interactive && control)
        {
            ImGui.SetCursorScreenPos(center-half);
            if (ImGui.InvisibleButton("toggleAll"u8,half*2))
            {
                LightControls.SetAll(v,active == 0);
                active = active == 0 ? Count : 0;
            }
            hot = ImGui.IsItemHovered();
            if (hot)
            {
                ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
                ImGui.SetTooltip(active == 0 ? "Turn all lights on"u8 : "Turn all lights off"u8);
            }
        }
        var tint = !control ? Dim : active == 0 ? Muted : active == Count ? Teal : Gold;
        d.AddRectFilled(center-half,center+half,tint,.2f*unit);
        if (hot) d.AddRect(center-half,center+half,Ink,.2f*unit,ImDrawFlags.None,.08f*unit);
        Text(d,center,unit,new ImColor8(6,14,20,255),
            active == 0 ? "OFF"u8 : active == Count ? "ON"u8 : "MIX"u8,2.7f*em);

        float top = MathF.Round(at.Y+3.84f*unit);
        float bottom = MathF.Round(at.Y+height-1.75f*unit);
        MasterTop = new float2(x,top)-viewport;
        MasterBottom = new float2(x,bottom)-viewport;
        if (bottom <= top) return;
        if (interactive && control)
        {
            ImGui.SetCursorScreenPos(new float2(at.X,top-.48f*unit));
            ImGui.InvisibleButton("ceiling"u8,new float2(size.X,bottom-top+.96f*unit));
            bool held = ImGui.IsItemActive() && ImGui.IsMouseDown(ImGuiMouseButton.Left);
            if (held || ImGui.IsItemHovered())
            {
                ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
                int next = _master;
                if (held)
                {
                    float y = ImGui.GetMousePos().Y;
                    next = Math.Abs(y-(top+bottom)*.5f) < .14f*unit ? 100 :
                        Brightness.FromPosition((bottom-y)/(bottom-top));
                }
                else if (ImGui.IsMouseClicked(ImGuiMouseButton.Right)) next = Brightness.Default;
                else if (ImGui.GetIO().MouseWheel != 0)
                    next = Math.Clamp(_master+MathF.Sign(ImGui.GetIO().MouseWheel),0,Brightness.Maximum);
                else ImGui.SetTooltip("Master brightness. Right-click to reset to 100%%."u8);
                if (next != _master)
                {
                    LightControls.SetMaster(v,next);
                    _master = next;
                }
            }
        }
        float level = bottom-Brightness.Position(_master)*(bottom-top);
        var color = !control ? Dim : _master == Brightness.Default ? Teal : Gold;
        float w = .15f*em;
        d.AddRectFilled(new float2(x-w,top),new float2(x+w,bottom),Track,2);
        if (level < bottom) d.AddRectFilled(new float2(x-w,level),new float2(x+w,bottom),color,2);
        for (int i=0; i<=4; ++i)
        {
            float tick = top+(bottom-top)*i*.25f;
            d.AddLine(new float2(x-1.2f*em,tick),new float2(x-(i==2 ? .38f : .85f)*em,tick),
                i==2 ? Muted : Track,Math.Max(1,.08f*unit));
        }
        var line = new float2(.52f*em,.1f*unit);
        d.AddRectFilled(new float2(x,level)-line,new float2(x,level)+line,color,2);
        Text(d,new float2(x,at.Y+height-.78f*unit),1.1f*unit,color,$"{_master}%",3.3f*em);
    }

    protected override void Popup(Vehicle v, float em, float2 viewport, bool interactive)
    {
        Picking = false;
        if (_open)
        {
            ImGui.OpenPopup("tint"u8);
            _open = false;
        }
        if (!ImGui.BeginPopup("tint"u8,ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoSavedSettings)) return;
        try
        {
            if (!interactive || !v.IsControllable || _picker < 0 || _picker >= Count)
            {
                ImGui.CloseCurrentPopup();
                return;
            }
            Picking = true;
            float3 rgb = _members[First(_picker)].Light.Template.ColorRgb;
            float width = Math.Clamp(13*em,170,320);
            ImGui.Text("Light color"u8);
            PickerTarget = ImGui.GetCursorScreenPos()+new float2(width*.61f,width*.22f)-viewport;
            ImGui.SetNextItemWidth(width);
            if (ImGui.ColorPicker3("##rgb"u8,ref rgb,ImGuiColorEditFlags.NoAlpha | ImGuiColorEditFlags.NoOptions |
                ImGuiColorEditFlags.NoSidePreview | ImGuiColorEditFlags.PickerHueBar |
                ImGuiColorEditFlags.DisplayRGB | ImGuiColorEditFlags.InputRGB | ImGuiColorEditFlags.Uint8))
                for (int i=First(_picker); i>=0; i=_members[i].Next)
                    LightControls.SetColor(v,_members[i].Light,rgb);
            if (ImGui.Button("Reset"u8)) ResetGroup(v,_picker);
            ImGui.SameLine();
            if (ImGui.Button("Done"u8)) ImGui.CloseCurrentPopup();
        }
        finally { ImGui.EndPopup(); }
    }

    protected override void Row(ImDrawListPtr d, Vehicle v, LightModule light, int i, float2 at, float2 size,
        float em, bool interactive, bool canHover, bool control)
    {
        var mid = at+new float2(0,size.Y*.5f);
        var left = new float2(MathF.Round(at.X+11.4f*em),mid.Y);
        var right = left+new float2(SliderWidth,0);
        var swatch = left-new float2(SwatchOffset,0);
        bool hover = canHover && ImGui.IsMouseHoveringRect(at,at+size);
        bool resetHot = false, tintHot = false;
        if (!control && hover) ImGui.SetTooltip("Full vehicle control required"u8);
        if (interactive && control)
        {
            ImGui.PushID((nint)light.InstanceId);
            ImGui.SetCursorScreenPos(at);
            if (ImGui.InvisibleButton("switch"u8,new float2(8.9f*em,size.Y))) LightControls.Toggle(v,light);
            ImGui.SetCursorScreenPos(at+new float2(8.9f*em,0));
            if (ImGui.InvisibleButton("color"u8,new float2(1.9f*em,size.Y)))
            {
                _picker = i;
                _open = true;
            }
            tintHot = ImGui.IsItemHovered();
            if (tintHot) ImGui.SetTooltip("Choose light color"u8);
            ImGui.SetCursorScreenPos(at+new float2(10.8f*em,0));
            ImGui.InvisibleButton("brightness"u8,new float2(size.X-13.8f*em,size.Y));
            bool held = ImGui.IsItemActive() && ImGui.IsMouseDown(ImGuiMouseButton.Left);
            bool track = ImGui.IsItemHovered();
            if (held || (track && ImGui.IsMouseClicked(ImGuiMouseButton.Right)))
            {
                hover = true;
                float dx = ImGui.GetMousePos().X-left.X;
                int request = Math.Abs(dx-SliderWidth*.5f) < .14f*em ? Brightness.Default : Brightness.FromPosition(dx/SliderWidth);
                int cap = held ? Math.Min(request,_master) : Brightness.Linked;
                for (int j=First(i); j>=0; j=_members[j].Next)
                {
                    var member = _members[j].Light;
                    if (LightControls.GetCap(member) != cap) LightControls.SetCap(v,member,cap);
                }
            }
            else if (track)
            {
                int saved = LightControls.GetCap(light);
                if (saved == Brightness.Linked) ImGui.SetTooltip("Linked to master brightness. Drag to set a cap."u8);
                else ImGui.SetTooltip($"Saved cap {saved}%%. Right-click to link to master.");
            }
            ImGui.SetCursorScreenPos(at+new float2(size.X-3*em,0));
            if (ImGui.InvisibleButton("reset"u8,new float2(3*em,size.Y))) ResetGroup(v,i);
            resetHot = ImGui.IsItemHovered();
            if (resetHot) ImGui.SetTooltip("Link to master and restore original colors"u8);
            ImGui.PopID();
        }

        d.AddRectFilled(at,at+size,hover ? new ImColor8(255,255,255,48) : Tile,.2f*em);
        if (hover)
        {
            Hovered = i;
            RowCenter = mid;
            if (control) ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
            d.AddRect(at,at+size,Ink,.2f*em,ImDrawFlags.None,Math.Max(1,.075f*em));
        }
        bool on = Active(light);
        var accent = !control ? Dim : on ? Teal : Gold;
        var box = mid+new float2(1.05f*em,0);
        var half = new float2(.51f*em);
        d.AddRect(box-half,box+half,accent,.14f*em,ImDrawFlags.None,.09f*em);
        if (on)
        {
            var corner = box+new float2(-.07f,.22f)*em;
            d.AddLine(box-new float2(.32f,.03f)*em,corner,accent,.14f*em);
            d.AddLine(corner,box+new float2(.34f,-.26f)*em,accent,.14f*em);
        }
        var label = mid+new float2(5.24f*em,0);
        ref var group = ref _rows[i];
        Text(d,label-new float2(0,.51f*em),1.06f*em,control ? Ink : Dim,group.Name,6.63f*em);
        if (group.Count > 1)
            Text(d,label+new float2(0,.57f*em),.88f*em,Muted,$"#{i+1:00}  {group.Count} lights",6.7f*em);
        else
        {
            string kind = light.TemplateId;
            if (light.Template.DisableInIva || kind == "Light" || kind.Length > 10)
                kind = light.Template.Type == LightModule.TemplateData.LightType.Spot ? "Spot" : "Point";
            Text(d,label+new float2(0,.57f*em),.88f*em,Muted,$"#{i+1:00}  {kind}",6.7f*em);
        }

        float radius = .61f*em;
        float3 rgb = light.Template.ColorRgb;
        d.AddCircleFilled(swatch,radius,(ImColor8)new float4(rgb,1),24);
        for (int j=_members[First(i)].Next; j>=0; j=_members[j].Next)
        {
            float3 other = _members[j].Light.Template.ColorRgb;
            if (other.X == rgb.X && other.Y == rgb.Y && other.Z == rgb.Z) continue;
            d.PushClipRect(swatch-new float2(0,radius),swatch+new float2(radius),true);
            d.AddCircleFilled(swatch,radius,(ImColor8)new float4(other,1),24);
            d.PopClipRect();
            break;
        }
        d.AddCircle(swatch,radius,tintHot ? Teal : Muted,24,tintHot ? .14f*em : 1);

        int savedPercent = LightControls.GetCap(light);
        int value = Brightness.Effective(savedPercent,_master);
        var handle = left+new float2(SliderWidth*Brightness.Position(value),0);
        var middle = (left+right)*.5f;
        var tick = new float2(0,.34f*em);
        var color = !control ? Dim : savedPercent == Brightness.Linked ? Teal : Gold;
        var ceiling = left+new float2(SliderWidth*Brightness.Position(_master),0);
        d.AddLine(left,ceiling,Track,.25f*em);
        if (_master < Brightness.Maximum)
        {
            d.AddLine(ceiling,right,Tile,.25f*em);
            d.AddLine(ceiling-tick,ceiling+tick,Gold,Math.Max(1,.08f*em));
        }
        if (value > 0) d.AddLine(left,handle,color,.25f*em);
        d.AddLine(middle-tick,middle+tick,Muted,Math.Max(1,.07f*em));
        var line = new float2(.1f,.49f)*em;
        d.AddRectFilled(handle-line,handle+line,color,.07f*em);
        Text(d,right+new float2(1.95f*em,0),1.04f*em,control ? Ink : Dim,$"{value}%",2.72f*em);
        var reset = mid+new float2(size.X-1.58f*em,0);
        var pad = new float2(1.32f,.77f)*em;
        d.AddRectFilled(reset-pad,reset+pad,resetHot ? Track : Tile,.18f*em);
        Text(d,reset,.88f*em,control ? Ink : Dim,"Reset"u8,2.4f*em);
    }
}
