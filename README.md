# Education Planner Info View

A Cities: Skylines II code mod that adds an info view showing **where** the children who need a school live, **which** schools still have room, and **who** is about to miss out.

- **Paradox Mods:** https://mods.paradoxplaza.com/mods/164759/Windows
- **Forum thread:** https://forum.paradoxplaza.com/forum/threads/education-planner-info-view-whos-in-school-whos-waiting-and-where.1946985/

To play with it, subscribe on Paradox Mods. This repository is the source code.

![Education Planner with an elementary school selected and lines to its students' homes](Education/Properties/Screenshots/01_elementary_lines.jpg)

## What it does

- **Elementary**: homes colored by children without a school place, all school-age children, or homes too far from a school; schools colored by how full they are. A forecast shows the next 5 months.
- **High school, College, University**: who could study at that level but doesn't, how full the schools are, dropout rates, and who studies outside the city.
- **Workers**: residents and staff working in jobs below their education.
- **Districts**: pick one or more districts and the panel numbers and map colors on every tab follow. The list shows the eligible people in each district for every school level.
- **School trip lines**: click a school or a home to see who travels where, colored by trip time.
- **Hover readout**: the numbers for any home or school.
- Nothing is stored in the save; safe to add or remove at any time.

## Under the hood

The mod only reads the game's data. It doesn't replace or patch any game system.

- `KidCounts.cs`: the counting rules (`KidLookups`), shared by the map, the panel and the tooltip so the three always agree. They follow the game's own `ApplyToSchoolSystem`, `GraduationSystem` and `EducationInfoviewUISystem`.
- `ColorCache.cs` and `EducationColorSystem.cs`: work out building colors in background jobs about once a second, and put them on the buildings right after the game's `ObjectColorSystem`.
- `EducationStatsSystem.cs`: the panel numbers and the district list.
- `DistrictFilter.cs`: the picked districts. A building counts in the district it stands in (`CurrentDistrict`).
- `SchoolCommuteSystem.cs`: the school trip lines.
- `EducationTooltipSystem.cs`: the hover readout.
- `UI/Education.mjs`: the panel, written by hand, so there is no UI build step. It extends the game's info view panel, which makes it the part most likely to need attention after a game patch.

## Building

1. Install the Cities: Skylines II modding toolchain from the game (Options › Modding).
2. Open `Education.slnx` in Visual Studio 2022 (17.13 or newer) or later.
3. Build. The toolchain copies the build into the game's local `Mods` folder.

## License

MIT, see [LICENSE](LICENSE). Feel free to learn from it or reuse it.

This mod was created with the assistance of AI.
