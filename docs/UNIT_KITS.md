# Unit kits

What each unit's model actually wears and carries, plus a one-line historical note where the
model departs from the sources. Keys match `UnitModelRenderer.ModelNames`
("faction/UnitName" -> asset under `Assets/Resources/Units`).

Source rigs: `tools/art/generate_units.py` (all 21 rigs) and `tools/art/build_legionary_hd.py`
(the HD legionary). Epirote, Seleucid, Parthian and Egyptian units have no baked model yet - they
fall back to the procedural class meshes in `SoldierRenderer` - so they have no entry here.

## Rome

**Legionary** (`legionary`) - HD remake, 6,786 tris/pose
Kit: lorica segmentata (six hoops, collar plate, three shoulder lames per side), Montefortino
helmet with crest, cheek guards and neck guard, scutum with boss, laurel wreath and gold wings,
gladius, pilum on the back, pugio, cingulum with studded apron, focale, caligae, hip satchel.
History: segmentata is early Imperial (1st-3rd c. AD); a Marian-era legionary would wear lorica
hamata (mail). The model keeps the segmentata look the game already had.

**Principes** (`principes`) retain their previous spear, mail and shield model in a separate
asset.

**Hastati** (`hastati`, 4,704 triangles per pose) use the approved short sword, bronze chest
plate and curved red shield. The formation still uses its existing gameplay stats.

**Triarii** (`triarii`, 5,084 triangles per pose) use the approved long spear, mail, red shield
and three red helmet feathers.

**Velites** (`velites`) use a pelt hood, small round shield and light javelins.

**Auxilia** (`auxilia`) use a bronze helmet, scale vest, oval shield and javelins.

**Consul** (`centurion` rig)
Kit: Montefortino helmet with transverse crest, bronze cuirass, scutum, gladius, pteruges, cloak,
pilum on the back.
History: a consul is a general - he would wear a muscle cuirass, a paludamentum and a
front-to-back crest; the transverse crest is a centurion's mark.

**Militia** (`militia`) use a leather cap and vest, spear, and round levy shield.

**Equites** (`equites`, mounted)
Kit: Montefortino helmet, mail, round shield, lance, tunic, cloak, bay horse.
History: Roman cavalry with the parma (round shield) - matches the model.

**Sagittarii** (`sagittarii`) use a red head wrap, bow, held arrow, and back quiver.

Use `tools/art/bake_republican_roster.py` with the approved `Republican Infantry - Warrior Faces.blend`
to regenerate these six animated assets and the editable Blender review for Militia and ranged units.
The four light infantry kits are defined in `tools/art/republican_kits.py`.

## Carthage

**Libyan Spearmen** (`libyan_spearmen`)
Kit: Punic helmet, scale armour, round shield, spear, tunic.
History: the sources give Libyan spearmen linen cuirasses; scale is plausible but less likely.

**Sacred Band** (`sacred_band`)
Kit: crested Punic helmet, bronze cuirass, large round shield, spear, pteruges, white cloak.
History: the Sacred Band wore bronze or linen cuirasses - the model is a reasonable elite look.

**Numidian Cavalry** (`numidian_cavalry`, mounted)
Kit: leather cap, no armour, small round shield, lance, tunic, dun horse.
History: matches the sources - unarmoured horsemen with a small shield.

**Carthaginian Cavalry** (`carthaginian_cavalry`, mounted)
Kit: Punic helmet, mail, round shield, lance, tunic, white cloak, dark horse.
History: the heavy Carthaginian cavalry wore mail - matches the model.

**Iberian Swordsmen** (`iberian_swordsmen`)
Kit: leather cap, mail, small round shield, kopis, tunic.
History: accurate - mail, the caetra (small round shield) and the falcata/kopis.

**Balearic Slingers** (`balearic_slingers`)
Kit: no helmet, no armour, no shield, sling, tunic.
History: accurate - the Balearics fought unarmoured with slings.

**Phoenician Archers** (`phoenician_archers`)
Kit: Punic helmet, linen armour, no shield, bow, tunic.
History: plausible light archer kit.

**Hannibal** (`hannibal`)
Kit: crested Punic helmet, bronze cuirass, large round shield, kopis, pteruges, cloak.
History: a commander's kit - plausible; the sources do not describe his panoply in detail.

## Gauls

**Gallic Warrior** (`gallic_warrior`)
Kit: horned helmet, mail, oval shield, long sword, trousers, dark cloak.
History: mail, the oval shield, the long La Tene sword and braccae are all right; horned helmets
are a modern trope, not attested for Iron Age Gauls.

**Gaesatae** (`gaesatae`)
Kit: no helmet, no armour, no shield, axe, trousers.
History: Polybius has them fighting bare-chested with gold torcs and long swords, not axes.

**Gallic Archers** (`gallic_archers`)
Kit: hood, no armour, no shield, bow, trousers.
History: light skirmisher kit - consistent.

**Gallic Slingers** (`gallic_slingers`)
Kit: hood, no armour, no shield, sling, trousers.
History: light skirmisher kit - consistent.

**Chieftain** (`chieftain`)
Kit: horned crest helmet, mail, oval shield, long sword, trousers, cloak.
History: an elite warrior - mail and oval shield are right, the horned helmet is not.

**Gallic Cavalry** (`gallic_cavalry`, mounted)
Kit: horned helmet, mail, oval shield, lance, trousers, dark cloak, bay horse.
History: mail and the oval shield are right; the horned helmet is not.

**Gallic Spearmen** (`gallic_spearmen`)
Kit: leather cap, linen armour, oval shield, spear, trousers.
History: the common levy - consistent with the sources.

**Gallic Noble Cavalry** (`gallic_noble_cavalry`, mounted)
Kit: horned helmet, bronze cuirass, round shield, lance, trousers, white cloak, grey horse.
History: a bronze cuirass marks an elite; the horned helmet is again the trope.

## Greeks

**Hoplite** (`hoplite`)
Kit: Corinthian helmet, linothorax, hoplon, spear, pteruges.
History: the classic hoplite panoply - matches the model.

**Spartan Royal Guard** (`spartan_royal_guard`)
Kit: Corinthian helmet with transverse crest, bronze cuirass, hoplon, spear, pteruges, red cloak.
History: the transverse crest is a modern convention; Spartans wore a front-to-back crest.

**Peltast** (`peltast`)
Kit: leather cap, linen armour, pelta shield, javelins, tunic.
History: accurate - the pelta and javelins are the defining kit.

**Strategos** (`strategos`)
Kit: crested Corinthian helmet, bronze cuirass, hoplon, kopis, pteruges, cloak.
History: a commander's kit - plausible.

**Companion Cavalry** (`companion_cavalry`, mounted)
Kit: Corinthian helmet, bronze cuirass, round shield, lance, pteruges, cloak, dark horse.
History: the Companions wore a linothorax or bronze cuirass and the xyston - plausible.

**Thessalian Cavalry** (`thessalian_cavalry`, mounted)
Kit: Corinthian helmet, linothorax, round shield, lance, pteruges, bay horse.
History: the best Greek cavalry of the classical period - kit matches.

**Greek Archers** (`greek_archers`)
Kit: leather cap, linen armour, no shield, bow, tunic.
History: light archer kit - consistent.

**Greek Heavy Cavalry** (`greek_heavy_cavalry`, mounted)
Kit: Corinthian helmet, scale armour, large round shield, lance, pteruges, bay horse.
History: scale armour suits later Hellenistic heavy cavalry, who usually rode without a shield
and with a longer lance.

## Keeping this file current

The kit lines come from the `UNITS` table in `tools/art/generate_units.py`, and from
`build_legionary_hd.py` for the HD legionary. When a unit is remade or its rig changes, update its
entry - including the triangle count - in the same change.
