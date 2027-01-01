"""Run the standard showcase, adding a transparent approximation of the KSA glass pass."""
import sys
from pathlib import Path
sys.path.insert(0,str(Path(__file__).resolve().parents[3]/'tools/modeling'))
import ksa_preview_lighting as preview
import showcase

sun = preview.direct_sun

def with_window(material,*args,**kwargs):
    axis = sun(material,*args,**kwargs)
    if material.name.startswith('CNN Window'):
        tree = material.node_tree
        out = next(n for n in tree.nodes if n.type=='OUTPUT_MATERIAL')
        glow = out.inputs[0].links[0].from_socket
        pane = tree.nodes.new('ShaderNodeBsdfTransparent')
        pane.inputs[0].default_value = (.72,.88,.99,1)
        mix = tree.nodes.new('ShaderNodeMixShader')
        mix.inputs[0].default_value = .12
        tree.links.new(pane.outputs[0],mix.inputs[1])
        tree.links.new(glow,mix.inputs[2])
        tree.links.new(mix.outputs[0],out.inputs[0])
    return axis

preview.direct_sun = with_window
showcase.main()
