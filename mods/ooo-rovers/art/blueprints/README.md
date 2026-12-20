# Rover design drawings

Regenerate the measured SVGs from the editable Blender files with `art/make.ps1 -Stage blueprints`. The drawings measure the evaluated render geometry in millimetres; mounting points, hulls and mechanical travel are specified in `dims.json` and the native XML.

| Drawing | Family |
|---|---|
| [R-01](wheel-family.svg) | Five wheels |
| [R-02](hub-motors.svg) | Four hub motors |
| [R-03](double-wishbone.svg) | Independent suspension |
| [R-04](rocker-bogie-small.svg) | Small rocker-bogie, left and right |
| [R-05](rocker-bogie-medium.svg) | Medium rocker-bogie, left and right |
| [R-06](chassis-boxes.svg) | Box chassis |
| [R-07](chassis-frames.svg) | Open frame and Dune chassis |
| [R-08](avionics.svg) | Rover cores |
| [R-09](battery-packs.svg) | Rover batteries |
| [R-10](mast-and-seats.svg) | Mast and seats |
| [R-11](common-fastener.svg) | Common stainless hex-head bolt |
| [R-12](core-fin.svg) | Core hardware, face plates, cable terminals, status lights, lid, arrow and OOPS plate |
| [R-13](frame-components.svg) | Reusable frame members and mounting plates |

The static assemblies reference the canonical collections in `Library.blend`. The 304 stainless fastener has a 6.35 mm exposed head height at nominal scale. Drawings of the legacy bespoke parts use their original authored Blender scenes. The neutral assembly views include the renderable hardware and exclude picking and collision geometry.
