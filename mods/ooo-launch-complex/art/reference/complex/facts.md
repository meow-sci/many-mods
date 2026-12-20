# Published facts for the launch complex models

Facts collected from published sources, for sizing and detailing the models. Where sources disagree, every figure is
given with its source. Figures marked "derived" were worked out by us from the sourced figures; figures marked
"seen" were read off the photographs in this folder.

## Amazon Spheres (Seattle) — model for the round buildings

| Item | Figure | Source |
|---|---|---|
| Form | Three intersecting spheres ("conjoined"), acting as one skylight, at the foot of an office tower | [Architect magazine][am], [Wikipedia][wp-sph] |
| Largest sphere | "over 90 feet high and 130 feet in diameter" (27 m high, 40 m across) | [Architectural Record][ar] |
| Heights | 80 to 95 ft (24 to 29 m) | [Wikipedia][wp-sph] |
| Pattern | Pentagonal hexecontahedron: a Catalan solid with 60 identical (irregular) pentagonal faces per sphere | [STRUCTURE magazine][sm], [MKA][mka], [Architectural Record][ar] |
| Module | Each pentagon is one prefabricated steel module of five welded arches; inside it the bars branch in a "fighter jet" pattern | [Architectural Record][ar], [STRUCTURE magazine][sm] |
| Module count | 180 elongated pentagonal modules for the three spheres (60 per sphere, less the parts cut away where spheres meet); MKA's page says 105 "Catalans" | search summary citing NAIOP; [MKA][mka] |
| Members | Curved tube (HSS) steel rolled to a few fixed curvatures; nodes cut from curved plate. Originally designed as curved box sections of plate | [STRUCTURE magazine][sm], [MKA][mka] |
| Steel | 620 short tons (560 t), erected in about 6 weeks; first steel February 2016, frame done March 2016 | [STRUCTURE magazine][sm], [Wikipedia][wp-sph], [seattlespheres.com][ss] |
| Accuracy | Erected steel within 1/32 in of the 3D model; 18 drawing sheets for the Catalan steel | [STRUCTURE magazine][sm] |
| Steel colour | Painted white (seen: warm white, slight sheen; intumescent coat only on the non-redundant arches) | [Wikipedia][wp-sph], [STRUCTURE magazine][sm] |
| Base | A ring beam at the foot of the spheres carries gravity, wind and seismic loads down to columns of the floors below (reported as a 400,000 lb ring beam) | search summary citing NAIOP / Smithsonian Channel; not confirmed in a page we read |
| Glass panes | 2,643 (Seattle Spheres site, Enclos); "over 2,600" (Wikipedia); 3,045 (MKA) | as named |
| Glass make-up | Triangular double-laminated insulating units: four 5 mm lites of Vitro Starphire ultra-clear (low-iron) glass, Solarban 60 low-e coating facing the air space. Solarban 60 on Starphire in a 1 in unit: 74 % visible light, SHGC 0.41 | [Vitro case study][vitro] |
| Glass support | Point-supported insulated units on a custom AESS (architecturally exposed) steel frame; façade by Enclos | search summary citing [Enclos][enclos] |
| Floors | Five freestanding floors / levels of workspace; the central sphere is four storeys | [MKA][mka], [Architectural Record][ar], [Wikipedia][wp-sph] |
| Size | Project 65,000 ft² (MKA) | [MKA][mka] |
| Planting | 40,000+ plants of 400+ species; four-storey living wall of 25,000 plants on the stair shaft; 55 ft *Ficus rubiginosa* "Rubi" lowered in through a bolted lid on the east sphere | [Wikipedia][wp-sph], [Architectural Record][ar] |
| Climate inside | Day about 72 °F (22 °C) at 60 % humidity, night about 55 °F (13 °C) at 85 % | [Architectural Record][ar] |
| Team | Architect NBBJ; structural engineer Magnusson Klemencic Associates; landscape Site Workshop | [Wikipedia][wp-sph] |
| Dates | Groundbreaking June 2015, last glass December 2016, opened 29 to 30 January 2018 | [seattlespheres.com][ss], [Wikipedia][wp-sph] |

Seen in the photographs (`amazon-spheres/`): the frame is a lattice of white bars that fork in Y shapes and swell where
they meet; every pentagon module is outlined by thicker bars, and the glass sits in small triangles between the bars
(roughly 15 to 25 triangles per module). Floors are concrete slabs with curved, rounded edges, hung inside the glass
on a concrete core; the steel never touches them. At the top of each sphere is a ring ("crown") of perforated steel
plate. Where two spheres meet, the shared seam is a heavy arched bar.

Design notes (derived): a pentagonal hexecontahedron is the dual of the snub dodecahedron; its 60 faces are
identical irregular pentagons with four short and one long edge. A low-poly model can use one pentagon module
(instanced 60 times, then cut by the neighbouring sphere) with the Y-branching bars as a mesh and the triangles of glass
as a separate transparent mesh.

## Integrate-Transfer-Launch (ITL) complex, Cape Canaveral — model for the rail line

| Item | Figure | Source |
|---|---|---|
| Concept | Rocket stacked on a mobile launch platform in the Vertical Integration Building (VIB), moved by rail to the Solid Motor Assembly Building (SMAB) for strap-on motors, then by rail to pad 40 or 41 | [Wikipedia][wp-itl], [CCSM][ccsm-itl] |
| Track | "Double-track" railway designed for the mobile launch platform (two parallel tracks under one platform); the platform and its "transporter/thrust mount" ride on both | [Wikipedia][wp-itl], [spp.fas.org][fas] |
| Gauge | Not published in any source we found. The ULA rail cars and trackmobiles run on ordinary track, so standard gauge (1,435 mm) is the working assumption; not confirmed | — |
| Rail system length | 19.9 miles of rail in the ITL area | [CCSM][ccsm-itl] |
| Railroad contract | $479,500 (B. B. McCormick, 30 July 1963), finished 1964 | [spp.fas.org][fas] |
| Locomotives (Titan) | A pair of EMD SW8 diesel-electric switchers, run side by side (one on each track) and linked by multiple-unit cables; SW8 No. 2021 served 82 Titan launches 1965 to 2005 | [CCSM locomotive][ccsm-loco], search summary citing a CCSM photo caption |
| VIB | 240 ft (73 m) high, four high bays in a line on the south face; demolished 2006 | [Wikipedia VIB][wp-vib] |
| SMAB | One central high bay and two low bays, 350 ton bridge crane | [Wikipedia][wp-itl] |
| Fill | 6.5 million yd³ (4.97 million m³) dredged from the Banana River for the ITL sites and three man-made islands | [Wikipedia][wp-itl], [spp.fas.org][fas] |
| Atlas V today | VIF to SLC-41 about 1,800 ft (550 m) north by rail; the mobile launch platform is pushed by a pair of trackmobiles, the trip takes about one hour | search summary citing Spaceflight Now and ULA |
| Speed (derived) | 1,800 ft in about 1 h is about 0.3 mph (0.5 km/h) on average | derived |
| Atlas V MLP | About 1.5 million lb (700 t) empty; 1.6 to 1.8 million lb with the rocket | search summary citing AIAA, ULA, Spaceflight Now |
| Vulcan VLP | 183 ft (56 m) tall, 1.3 million lb (590 t); runs on the same undercarriage rail cars and trackmobiles as Atlas V; 2.7 miles (4.3 km) of track from the SPOC to SLC-41 | [ULA blog][ula-vlp] |
| VIF-G | About 570 m (1,900 ft) south of SLC-41, linked by two parallel tracks; one bay, hammerhead gantry crane | [Wikipedia][wp-itl] |
| SPOC (old VIB site) | Roof raised by 13 m (45 ft); double-track rebuilt; indoor parking for a second launch platform | [Wikipedia][wp-itl] |
| Pad | SLC-41 has no fixed tower: four lightning masts on a ring, the platform carries its own umbilical tower | search summary citing ULA; seen in `itl-railway/` |

Seen in the photographs (`itl-railway/`): two parallel tracks set in a wide strip of concrete flush with the rail tops
(no ballast) near the pad and VIF; the platform rides on several multi-axle rail trucks per side; the trackmobiles are
small yellow road-rail switchers that push from behind.

## Launch pads — flame trench and deflector

| Item | Figure | Source |
|---|---|---|
| LC-39B trench | North side "about 571 feet long, 58 feet wide and 42 feet high" (174 × 17.7 × 12.8 m); the same page also says "the flame trench is 450 feet long" | [NASA LC-39B][nasa-39b] |
| Shuttle-era trench (39A/B, Wikipedia) | About 150 m long, 18 m wide, 13 m deep (older figures) | search summary citing Wikipedia "Flame trench" |
| LC-39B main deflector | About 57 ft wide, 43 ft high, 70 ft long; north face slopes at about 58°; about 150 steel plates of up to 4,000 lb | search summary citing NASA, [NASA LC-39B][nasa-39b] |
| Trench lining | More than 96,000 heat-resistant bricks in three sizes (one page: about 100,000); rated 2,000 to 5,600 °F depending on the page | [NASA LC-39B][nasa-39b] |
| Lightning protection | Three 600 ft masts joined by overhead catenary wires (taller than the 525 ft VAB) | [NASA LC-39B][nasa-39b] |
| Water | Water tower of about 400,000 gal; ignition overpressure and sound suppression peak flow 1.1 million gal/min, released in under 30 s | [NASA LC-39B][nasa-39b] |
| Cryogenics | LH2 sphere about 1.25 million gal usable | [NASA LC-39B][nasa-39b] |
| Hardstand | The catacomb roof under the pad deck is rated for 25.5 million lb | [NASA LC-39B][nasa-39b] |

Seen in the photographs (`launch-pad/`): trench walls are pale grey-beige refractory brick in a running bond; the
deflector is rusty brown steel plates bolted in overlapping rows; the pad deck is light concrete with dark scorch fans
running away from the trench mouth; the water tower is a white sphere on legs.

[am]: https://www.architectmagazine.com/?p=339645
[ar]: https://www.architecturalrecord.com/articles/13227-amazon-spheres-by-nbbj-open-in-seattle
[sm]: https://www.structuremag.org/article/amazon-spheres/
[mka]: https://www.mka.com/projects/amazon-in-the-regrade-the-spheres/
[wp-sph]: https://en.wikipedia.org/wiki/Amazon_Spheres
[ss]: https://www.seattlespheres.com/explore-the-building
[vitro]: https://projects.vitroglazings.com/amazon-spheres
[enclos]: https://enclos.com/project/the-spheres-at-amazon
[wp-itl]: https://en.wikipedia.org/wiki/Integrate-Transfer-Launch_Complex
[wp-vib]: https://en.wikipedia.org/wiki/Vertical_Integration_Building
[ccsm-itl]: https://ccspacemuseum.org/facilities/integrate-transfer-launch-itl-complex/
[ccsm-loco]: https://ccspacemuseum.org/artifacts/titan-locomotive/
[fas]: https://spp.fas.org/military/program/6555th/6555c4-4.htm
[ula-vlp]: https://blog.ulalaunch.com/blog/vulcan-centaur-launch-platform-rolls-to-pad-for-first-time
[nasa-39b]: https://www.nasa.gov/reference/launch-complex-39b/
