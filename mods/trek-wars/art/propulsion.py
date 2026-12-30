"""Native KSA propulsion for the prebuilt Enterprise. Assembly axes X up, Y starboard, Z bow."""
import math
import xml.etree.ElementTree as ET


def xyz(v):
    return dict(zip('XYZ', (format(x, '.10g') for x in v)))


def transform(parent, position, pitch=0, scale=1):
    t = ET.SubElement(parent, 'Transform')
    ET.SubElement(t, 'Position', xyz(position))
    ET.SubElement(t, 'Rotation', xyz((0, pitch, 0)))
    ET.SubElement(t, 'Scale', xyz((scale,)*3))


def center(source, root):
    total = x = z = 0
    for node in root.iter():
        if node.tag not in ('RootPartRef', 'PartRef'):
            continue
        part = source.find(f"Part[@Id='{node.get('InstanceOf')}']")
        mass = float(part.find('InertMasses/CustomMass/Mass').get('Kg'))
        pos = node.find('Transform/Position')
        x += mass * float(pos.get('X'))
        z += mass * float(pos.get('Z'))
        total += mass
    return x / total, 0, z / total


def add_propulsion(source, vehicle, uid):
    root = vehicle.find('RootPartRef')
    hull = source.find("Part[@Id='TW1701_Engineering']")
    com = center(source, root)
    dish = source.find("Part[@Id='TW1701_Deflector']")
    radio = ET.SubElement(ET.SubElement(dish, 'Components'), 'Antenna')
    ET.SubElement(radio, 'RangePower', Km='100000')
    ET.SubElement(radio, 'TransmitPower', W='20')
    bands = ET.SubElement(radio, 'Bands')
    ET.SubElement(bands, 'Band', Ref='S', Gain='6')
    ET.SubElement(bands, 'Band', Ref='X', Gain='19')
    # The picker only tests MeshView on SubParts. Reuse a scaled host mesh
    # over each dome for right-clicks without adding rendering or collisions.
    pick = ET.SubElement(source, 'SubPart', Id='TW1701_HelmPick')
    view = ET.SubElement(ET.SubElement(pick, 'Components'), 'MeshView')
    ET.SubElement(view, 'Mesh', Ref='TW1701_Primary_VM')
    saucer = root.find(".//PartRef[@InstanceOf='TW1701_Saucer']/Transform/Position")
    dx = float(saucer.get('X')) - com[0]
    dz = float(saucer.get('Z')) - com[2]
    # A short bright core. Stock RCS hides clean exhaust in atmosphere.
    # Let exit Mach set the length so it stays compact as air pressure drops.
    source.append(ET.fromstring("""
      <VolumetricExhaustTemplate Id="TW1701_LiftJet">
        <LengthWeights>
          <RadiusWeight Value="1" />
          <NozzlePressureWeight Value="0" />
          <JetExpansionWeight Value="0" />
          <ExitMachNumberWeight Value="3.5" />
        </LengthWeights>
        <Absorption>
          <Density Value="0" />
          <FakeCleanBurnInAtmosphere Value="false" />
        </Absorption>
        <Emission>
          <Brightness Value="480000" />
          <ColorGradient>
            <Color0 R="1" G="1" B="1" />
            <Color1 R="0.79" G="0.93" B="1" />
            <Color2 R="0.38" G="0.65" B="1" />
            <Color3 R="0.29" G="0.38" B="0.92" />
          </ColorGradient>
          <Flow><MachDiamonds><Brightness Value="10" /></MachDiamonds></Flow>
        </Emission>
        <Noise />
        <Quality><SampleCount Value="24" /></Quality>
      </VolumetricExhaustTemplate>"""))
    # Fictional high-energy hydrogen drive. KSA clamps temperature to the
    # reaction table, so define our own range without modifying stock H2.
    reaction = ET.SubElement(source, 'ThermalReaction', Id='TW1701_Field', Category='Thermal')
    ET.SubElement(reaction, 'Name', Value='Field-accelerated hydrogen')
    ET.SubElement(reaction, 'Description', Value='Enterprise propulsion reaction mass')
    ET.SubElement(ET.SubElement(reaction, 'Reactants'), 'Reactant', Ref='H2', Phase='Liquid', MassShare='1')
    temperatures = ET.SubElement(reaction, 'TemperatureConditions')
    for t in ('1000000000', '3000000000'):
        row = ET.SubElement(temperatures, 'TemperatureCondition', K=t)
        pressures = ET.SubElement(row, 'PressureConditions')
        for p in (1e5, 1e10):
            cell = ET.SubElement(pressures, 'PressureCondition')
            ET.SubElement(cell, 'LnPressure', Value=str(math.log(p)))
            ET.SubElement(cell, 'Gamma', Value='1.66667')
            ET.SubElement(cell, 'MolarMass', GPerMol='0.504')

    for key, title, stage, radius, fuel in [
        ('Lift', 'VTOL lift bank', 1, 7, 90000),
        ('Warp', 'Nacelle drive', 2, 13, 620000),
        ('RCS', 'Attitude control', 0, 6, 56000),
    ]:
        pid = 'TW1701_' + key
        part = ET.SubElement(source, 'Part', Id=pid, DisplayName='NCC-1701 / ' + title)
        ET.SubElement(ET.SubElement(part, 'EditorTags'), 'EditorTag', Ref='Interstellar' if stage else 'RCS')
        ref = ET.SubElement(root, 'PartRef', InstanceOf=pid, LocalInstanceId=str(next(uid)), Stage='0')
        pitch = -math.pi/2 if stage == 2 else 0
        transform(ref, com, pitch)
        ET.SubElement(ref, 'PartConnectorRef', Index='0', ConnectedLocalInstanceId=root.get('LocalInstanceId'))
        socket = ET.SubElement(hull.find('Connectors'), 'Connector', Key=key)
        plug = ET.SubElement(ET.SubElement(part, 'Connectors'), 'Connector', Key='Mount')
        transform(socket, (0, 0, com[2]+stage))
        transform(plug, (stage, 0, com[0]) if stage == 2 else (-com[0], 0, stage), math.pi-pitch)
        ET.SubElement(plug, 'Flags').text = 'ToSurface'
        mass = ET.SubElement(ET.SubElement(part, 'InertMasses'), 'CustomMass')
        ET.SubElement(mass, 'LocationAsmb', xyz((0, 0, 0)))
        ET.SubElement(mass, 'Mass', Kg='10000')
        ET.SubElement(mass, 'MassSpecificInertia', Ixx='10', Iyy='10', Izz='10')
        components = ET.SubElement(part, 'Components')
        if stage == 1:
            # Flatten the contact patch at the keel. Without this support
            # the top-heavy hull rolls off the launch pad while awaiting input.
            # Support the entire ship on the field, not just the mass of
            # this controller. Give the load-bearing part an explicit rating.
            part.set('CrashTolerance', '400000000')
            foot = ET.SubElement(components, 'Collider', Key='LandingField')
            box = ET.SubElement(ET.SubElement(foot, 'Colliders'), 'Box', Key='Keel')
            ET.SubElement(box, 'LocationAsmb', xyz((-com[0]-15.4, 0, 0)))
            ET.SubElement(box, 'Collider2Asmb', xyz((0, 0, 0)))
            for axis, size in zip('XYZ', (1, 24, 46)):
                ET.SubElement(box, 'Length'+axis, M=str(size))
        if stage:
            sub = ET.SubElement(ET.SubElement(part, 'SubParts'), 'SubPart', Key='Helm', Ref='TW1701_HelmPick')
            if stage == 1:
                transform(sub, (dx-13.6, 0, dz), scale=.13)
            else:
                transform(sub, (dz, 0, -dx-12), -pitch, scale=.20)
            ET.SubElement(ref, 'SubPartRef', InstanceOf='TW1701_HelmPick', LocalInstanceId=str(next(uid)), Stage='0')
            ET.SubElement(components, 'Control')
            ET.SubElement(ref, 'ControlData', InstanceOf='Control', LocalInstanceId=str(next(uid)), VehicleName='Enterprise')
        tank = ET.SubElement(ET.SubElement(components, 'Tank', Key='Reservoir'), 'SphericalTank')
        ET.SubElement(tank, 'LocationAsmb', xyz((0, 0, 0)))
        ET.SubElement(tank, 'Material', Ref='Aluminum.2014', Phase='Solid')
        ET.SubElement(tank, 'OuterRadius', M=str(radius))
        ET.SubElement(tank, 'WallThickness', Mm='4')
        role = 'Engine' if stage else 'Thruster'
        ET.SubElement(tank, 'RoleAffinity').text = role
        data = ET.SubElement(ref, 'TankData', InstanceOf='Reservoir', LocalInstanceId=str(next(uid)))
        ET.SubElement(data, 'RoleAffinity').text = role
        mole = ET.SubElement(data, 'Mole', SubstancePhaseId='H2(l)')
        ET.SubElement(mole, 'Mass', Kg=str(fuel))
        ET.SubElement(mole, 'MassFraction', Value='1')
        controllers = ET.SubElement(part, 'Rocket'+role+'Controllers')
        rockets = ET.SubElement(part, 'Rockets')
        cores = ET.SubElement(part, 'RocketCores')
        nozzles = ET.SubElement(part, 'RocketNozzles')

        def circuit(name, diameter, jets):
            ctl = ET.SubElement(controllers, 'Rocket'+role+'Controller', Key=name)
            ET.SubElement(ET.SubElement(ctl, 'Rockets'), 'Rocket', KeyRef=name+'Motor')
            saved = ET.SubElement(ref, role+'Controller', InstanceOf=name, LocalInstanceId=str(next(uid)),
                                  ActiveInStage='false' if stage else 'true')
            if stage:
                saved.set('Sequence', str(stage))
            rocket = ET.SubElement(rockets, 'Rocket', Key=name+'Motor')
            ET.SubElement(rocket, 'Core', KeyRef=name+'Core')
            exits = ET.SubElement(rocket, 'Nozzles')
            ET.SubElement(rocket, 'MinimumThrottle', Value='0.01')
            core = ET.SubElement(cores, 'ThermalCore', Key=name+'Core')
            feed = ET.SubElement(ET.SubElement(core, 'FeedsFroms'), 'FeedsFrom')
            ET.SubElement(feed, 'Container', KeyRef='Reservoir')
            ET.SubElement(core, 'Reaction', Ref='TW1701_Field')
            ET.SubElement(core, 'CoreTemperature', K='3000000000')
            ET.SubElement(core, 'MaxPressure', Bar='100000')
            ET.SubElement(core, 'ThermalEfficiency', Value='0.95')
            for i, (location, exhaust) in enumerate(jets):
                nk = name+'Exit'+str(i)
                ET.SubElement(exits, 'Nozzle', KeyRef=nk)
                nozzle = ET.SubElement(nozzles, 'DeLavalNozzle', Key=nk)
                size = diameter[i] if isinstance(diameter, list) else diameter
                ET.SubElement(nozzle, 'ExitDiameter', M=format(size, '.10g'))
                if stage == 1:
                    ET.SubElement(nozzle, 'FxExitDiameter', M='1.85' if i < 4 else '1.6')
                ET.SubElement(nozzle, 'AreaRatio', Value='10')
                ET.SubElement(nozzle, 'FlowEfficiency', Value='1')
                ET.SubElement(nozzle, 'ExpansionEfficiency', Value='1')
                ET.SubElement(nozzle, 'ExhaustLocation', xyz(location))
                ET.SubElement(nozzle, 'ExhaustDirection', xyz(exhaust))
                if stage == 1:
                    plume = ET.SubElement(ET.SubElement(nozzle, 'ReactionPlumes'), 'ReactionPlume', Default='true')
                    ET.SubElement(plume, 'VolumetricExhaust', Ref='TW1701_LiftJet')

        if stage == 1:
            # X is the measured underside of each mesh. Two mirrored pairs
            # on Engineering balance two saucer flanks and a center bow jet.
            keel = [((-depth-com[0], y, z-com[2]), (-1, 0, 0))
                    for y in (-6, 6) for z, depth in [(-22, 9.9), (8, 13.36)]]
            disk = [((dx-3.12, y, dz+z), (-1, 0, 0))
                    for y, z in [(-44, -10), (44, -10), (0, 41)]]
            # Common core and expansion ratio give equal thrust per unit
            # exit area. Cancel pitch moment and preserve total throat area.
            ratio = -sum(p[2] for p, _ in keel) / sum(p[2] for p, _ in disk)
            aft = 1.25 * math.sqrt(4 / (len(keel)+ratio*len(disk)))
            sizes = [aft]*len(keel) + [aft*math.sqrt(ratio)]*len(disk)
            circuit('VTOL', sizes, keel+disk)
        elif stage == 2:
            circuit('Nacelles', 2.71, [((0, 0, 0), (-1, 0, 0))])
        else:
            # Equal and opposite jets give a pure torque on each axis.
            for i, axis in enumerate('XYZ'):
                for sense in (-1, 1):
                    jets = []
                    for side in (-1, 1):
                        loc, vec = [0]*3, [0]*3
                        loc[(i+1)%3] = 45*side
                        vec[(i+2)%3] = sense*side
                        jets.append((loc, vec))
                    suffix = axis+('Pos' if sense > 0 else 'Neg')
                    circuit('Turn'+suffix, 1.05, jets)
                    direction = [0]*3
                    direction[i] = sense
                    circuit('Move'+suffix, .25, [((0, 0, 0), direction)])

    face_east(vehicle)


def face_east(vehicle):
    """KSA spawns +X up, +Y east and +Z north. Rotate the entire design
    around vertical so switching to the bridge helm needs almost no slew."""
    for node in vehicle.iter():
        if node.tag not in ('RootPartRef', 'PartRef'):
            continue
        pos = node.find('Transform/Position')
        y, z = float(pos.get('Y')), float(pos.get('Z'))
        pos.attrib.update(Y=format(z, '.10g'), Z=format(-y or 0, '.10g'))
        rot = node.find('Transform/Rotation')
        # R_x(-90) R_y(-90) = R_z(90) R_x(-90) for the bridge.
        yaw = math.pi/2 if node.get('InstanceOf') == 'TW1701_Warp' else 0
        rot.attrib.update(xyz((-math.pi/2, 0, yaw)))
