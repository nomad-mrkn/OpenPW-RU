# Mission and skirmish berry stock

Map Default uses the imported stock on each bush and the actor's authored
amount when the map omits a stock. OPW-26 established that stock is stored
per bush. Primitive 1 includes stocks of 1,500, 3,500, and 5,000, and two
different stocks share the same art variant. Dino Legend has 144 bushes
with 4,000 berries and two with 3,000. See [Berry stocks and hover counts](berry-counts.md).

An amount option could multiply these stocks or assign a fixed amount per
bush. The option offers fixed amounts of 1,000, 4,000, 8,000, 12,000,
16,000, and 20,000. The selected value sets each bush's starting stock
and regrowth cap. Map Default preserves differences between individual
bushes. The preset values are OpenPW settings. The original-game evidence
establishes the map defaults.

Both launch screens submit the choice as the world lobby option
`berrybushamount`. Each bush reads the synchronized setting as it is
created. The campaign picker opens the stock mission browser for the
selected mission, with the other missions removed from that browser's
list so campaign progression still governs access. The multiplayer lobby
uses the same option and keeps the separate player starting resource
setting.

The headless `tools/tests/BerryStock` probe uses the existing converters
with the licensed original map archives and installed content. It opens
the campaign picker and skirmish lobby with OpenRA's Null platform,
selects options through the widgets, starts the games, and inspects
world stock, the cap, player resources, tick duration, and fog.
