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
    private bool _open;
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

    protected override void DrawMaster(ImDrawListPtr d, Vehicle v, float2 at, float height, float em, float2 viewport, bool interactive)
    {
        int active = 0;
        for (int i=0; i<Count; ++i)
            if (Active(_members[First(i)].Light)) ++active;
        var size = new float2(3.65f*em,height);
        var middle = at+size*.5f;
        d.AddRectFilled(at,at+size,Tile,.2f*em);
        Text(d,new float2(middle.X,at.Y+.85f*em),.96f*em,Ink,"ALL"u8,3*em);
        if (height > 7*em)
            Wheel.Bulb(d,middle-new float2(0,2*em),em*.073f,active == 0 ? Dim : Gold);
        var center = middle+new float2(0,height > 7*em ? 1.27f*em : .56f*em);
        var hit = new float2(2.93f*em,Math.Min(1.95f*em,height*.26f));
        for (int i=0; i<2; ++i)
        {
            bool on = i == 0;
            var point = center + new float2(0,(i-.5f)*(hit.Y+.2f*em));
            if (on) MasterTop = point-viewport;
            else MasterBottom = point-viewport;
            bool hot = false;
            var p = point-hit*.5f;
            if (interactive && v.IsControllable)
            {
                ImGui.SetCursorScreenPos(p);
                if (ImGui.InvisibleButton(on ? "allOn"u8 : "allOff"u8,hit))
                    LightControls.SetAll(v,on);
                hot = ImGui.IsItemHovered();
                if (hot) ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
            }
            bool selected = active == (on ? Count : 0);
            var tint = !v.IsControllable ? Dim : on ? Teal : Gold;
            d.AddRectFilled(p,p+hit,selected ? tint : hot ? Track : Tile,.18f*em);
            Text(d,point,em,selected ? new ImColor8(6,14,20,255) : tint,on ? "ON"u8 : "OFF"u8,2.7f*em);
        }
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
                int percent = !held || Math.Abs(dx-SliderWidth*.5f) < .14f*em ? 100 : Brightness.FromPosition(dx/SliderWidth);
                for (int j=First(i); j>=0; j=_members[j].Next)
                {
                    var member = _members[j].Light;
                    if (LightControls.Percent(member) != percent) LightControls.SetBrightness(v,member,percent);
                }
            }
            else if (track) ImGui.SetTooltip("Center is 100%%. Right-click to restore brightness."u8);
            ImGui.SetCursorScreenPos(at+new float2(size.X-3*em,0));
            if (ImGui.InvisibleButton("reset"u8,new float2(3*em,size.Y))) ResetGroup(v,i);
            resetHot = ImGui.IsItemHovered();
            if (resetHot) ImGui.SetTooltip("Restore original brightness and color"u8);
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

        int value = LightControls.Percent(light);
        var handle = left+new float2(SliderWidth*Brightness.Position(value),0);
        var middle = (left+right)*.5f;
        var tick = new float2(0,.34f*em);
        var color = !control ? Dim : value == 100 ? Teal : Gold;
        d.AddLine(left,right,Track,.25f*em);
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
