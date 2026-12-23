using System.Collections.Generic;
using Colossal;

namespace Education
{
    public class LocaleEN : IDictionarySource
    {
        private readonly EducationSettings m_Setting;

        public LocaleEN(EducationSettings setting)
        {
            m_Setting = setting;
        }

        public IEnumerable<KeyValuePair<string, string>> ReadEntries(IList<IDictionaryEntryError> errors, Dictionary<string, int> indexCounts)
        {
            string view = EducationInfoview.InfoviewName;
            string without = EducationInfoview.WithoutPlaceModeName;
            string all = EducationInfoview.AllKidsModeName;
            string schools = EducationInfoview.SchoolsModeName;

            Dictionary<string, string> entries = new Dictionary<string, string>
            {
                // Info view menu and legend
                { $"Infoviews.INFOVIEW[{view}]", "Education Planner" },
                { $"Infoviews.INFOVIEW_DESCRIPTION[{view}]", "Shows where the children old enough for elementary school live, and how full your elementary schools are, so you can see where a new school is needed. Homes are colored by the number of children, not the share: a tower with 300 children stands out far more than a house with 2. Hover a building for its numbers." },

                { $"Infoviews.INFOMODE[{without}]", "Children without a school place" },
                { $"Infoviews.INFOMODE_TOOLTIP[{without}]", "Homes colored by how many of their children are old enough for elementary school but not in one. \"Hide children waiting under\" in the panel leaves out children who only just became school age. Only one of the home modes can be on at a time." },
                { $"Infoviews.LABEL[{without}Low]", "A few children" },
                { $"Infoviews.LABEL[{without}High]", "Many children" },

                { $"Infoviews.INFOMODE[{all}]", "All school-age children" },
                { $"Infoviews.INFOMODE_TOOLTIP[{all}]", "Homes colored by how many children are old enough for elementary school, whether they're in one or not: where the demand for school places is. Only one of the home modes can be on at a time." },
                { $"Infoviews.LABEL[{all}Low]", "A few children" },
                { $"Infoviews.LABEL[{all}High]", "Many children" },

                { $"Infoviews.INFOMODE[{EducationInfoview.SchoolDistanceModeName}]", "Far from elementary school" },
                { $"Infoviews.INFOMODE_TOOLTIP[{EducationInfoview.SchoolDistanceModeName}]", "Homes whose happiness panel shows a negative \"Walking distance to Elementary School\": the street has too little elementary school coverage for the children living there. It only counts for children, and lowers their well-being, which also makes them slower to graduate. The more children per household, the stronger the color. Homes without children, or close enough to a school, aren't colored. Only one of the home modes can be on at a time." },
                { $"Infoviews.LABEL[{EducationInfoview.SchoolDistanceModeName}Low]", "A little" },
                { $"Infoviews.LABEL[{EducationInfoview.SchoolDistanceModeName}High]", "A lot" },

                { $"Infoviews.INFOMODE[{schools}]", "Elementary schools" },
                { $"Infoviews.INFOMODE_TOOLTIP[{schools}]", "Elementary schools colored by how full they are: green has plenty of free seats, red is full. A school the game has shut down (no power, no budget...) offers no seats and shows as full." },
                { $"Infoviews.LABEL[{schools}Low]", "Empty" },
                { $"Infoviews.LABEL[{schools}High]", "Full" },
            };

            // Higher levels: one home mode and one school mode per level, each on its own tab.
            string[] who = { "", "", "Teens and adults", "Teens and adults", "Adults" };
            string[] before = { "", "", "elementary school", "high school", "high school" };
            for (int level = 2; level <= 4; level++)
            {
                string name = EducationInfoview.LevelNames[level];
                string lower = name.ToLowerInvariant();
                string candidates = EducationInfoview.CandidatesModeName(level);
                string levelSchools = EducationInfoview.LevelSchoolsModeName(level);
                entries[$"Infoviews.INFOMODE[{candidates}]"] = $"Could go to {lower}";
                entries[$"Infoviews.INFOMODE_TOOLTIP[{candidates}]"] = $"Homes colored by how many residents could study at {lower} by the game's rules but don't: {who[level].ToLowerInvariant()} who finished {before[level]} and aren't studying. Whether they actually apply depends on their well-being and willingness, so not all of them will.";
                entries[$"Infoviews.LABEL[{candidates}Low]"] = "A few people";
                entries[$"Infoviews.LABEL[{candidates}High]"] = "Many people";
                entries[$"Infoviews.INFOMODE_TOOLTIP[{levelSchools}]"] = $"{name} buildings colored by how full they are: green has plenty of free seats, red is full. One that the game has shut down offers no seats and shows as full.";
                entries[$"Infoviews.LABEL[{levelSchools}Low]"] = "Empty";
                entries[$"Infoviews.LABEL[{levelSchools}High]"] = "Full";
            }
            entries[$"Infoviews.INFOMODE[{EducationInfoview.LevelSchoolsModeName(2)}]"] = "High schools";
            entries[$"Infoviews.INFOMODE[{EducationInfoview.LevelSchoolsModeName(3)}]"] = "Colleges";
            entries[$"Infoviews.INFOMODE[{EducationInfoview.LevelSchoolsModeName(4)}]"] = "Universities";

            // Workers tab
            string overHomes = EducationInfoview.OverqualifiedHomesModeName;
            string overJobs = EducationInfoview.OverqualifiedJobsModeName;
            entries[$"Infoviews.INFOMODE[{overHomes}]"] = "Overqualified workers";
            entries[$"Infoviews.INFOMODE_TOOLTIP[{overHomes}]"] = "Homes colored by how many residents work in a job below their education, like a highly educated cim in an educated-level job.";
            entries[$"Infoviews.LABEL[{overHomes}Low]"] = "A few people";
            entries[$"Infoviews.LABEL[{overHomes}High]"] = "Many people";
            entries[$"Infoviews.INFOMODE[{overJobs}]"] = "Overqualified staff";
            entries[$"Infoviews.INFOMODE_TOOLTIP[{overJobs}]"] = "Workplaces colored by the share of their employees working below their education. Strong color: most of the staff could do a higher job, if the city had one.";
            entries[$"Infoviews.LABEL[{overJobs}Low]"] = "A few";
            entries[$"Infoviews.LABEL[{overJobs}High]"] = "All";

            // Options page
            if (m_Setting != null)
            {
                entries[m_Setting.GetSettingsLocaleID()] = "Education Planner Info View";
                entries[m_Setting.GetOptionTabLocaleID(EducationSettings.kSection)] = "Main";
                entries[m_Setting.GetOptionTabLocaleID(EducationSettings.kGuideSection)] = "Guide";
                entries[m_Setting.GetOptionGroupLocaleID(EducationSettings.kGroupOpening)] = "Opening the view";
                entries[m_Setting.GetOptionGroupLocaleID(EducationSettings.kGroupColors)] = "Colors";
                entries[m_Setting.GetOptionGroupLocaleID(EducationSettings.kGroupHover)] = "Tooltip";
                entries[m_Setting.GetOptionGroupLocaleID(EducationSettings.kGroupDeveloper)] = "Developer";
                entries[m_Setting.GetOptionGroupLocaleID(EducationSettings.kGuideColors)] = "Colors";
                entries[m_Setting.GetOptionGroupLocaleID(EducationSettings.kGuideMisc)] = "Good to know";

                entries[m_Setting.GetOptionLabelLocaleID(nameof(EducationSettings.ToggleViewKey))] = "Key to open or close the view";
                entries[m_Setting.GetOptionDescLocaleID(nameof(EducationSettings.ToggleViewKey))] = "Optional keyboard shortcut for the Education Planner info view. None is set by default, since the game already uses many keys; click to choose your own.";
                entries[m_Setting.GetBindingKeyLocaleID(EducationSettings.kToggleViewAction)] = "Open or close the Education Planner view";
                entries[m_Setting.GetBindingMapLocaleID()] = "Education Planner Info View";
                entries[m_Setting.GetOptionLabelLocaleID(nameof(EducationSettings.ShowTopButton))] = "Show top-left button";
                entries[m_Setting.GetOptionDescLocaleID(nameof(EducationSettings.ShowTopButton))] = "Adds a button to the row at the top left of the screen that opens and closes the Education Planner info view in one click. Off by default.";

                entries[m_Setting.GetOptionLabelLocaleID(nameof(EducationSettings.OpenInMode))] = "Homes show at first";
                entries[m_Setting.GetOptionDescLocaleID(nameof(EducationSettings.OpenInMode))] = "Which home mode is on when the view first opens after you load or start a city. While you play, the view remembers what you last ticked.";
                entries[m_Setting.GetEnumValueLocaleID(StartMode.WithoutPlace)] = "Children without a school place";
                entries[m_Setting.GetEnumValueLocaleID(StartMode.AllSchoolAge)] = "All school-age children";
                entries[m_Setting.GetOptionLabelLocaleID(nameof(EducationSettings.OpenWithSchools))] = "Open with Elementary schools ticked";
                entries[m_Setting.GetOptionDescLocaleID(nameof(EducationSettings.OpenWithSchools))] = "Whether elementary schools are colored by how full they are when the view first opens after you load or start a city.";

                entries[m_Setting.GetOptionLabelLocaleID(nameof(EducationSettings.FullColorKids))] = "Homes: strongest color at";
                entries[m_Setting.GetOptionDescLocaleID(nameof(EducationSettings.FullColorKids))] = "Number of children in one home building that gives the strongest color. Any child at all already shows a clear color. In a city of houses, a low number like 5 shows small differences; in a city of towers, raise it so only the really big clusters stand out. Also in the view's panel.";

                entries[m_Setting.GetOptionLabelLocaleID(nameof(EducationSettings.MinWaitDays))] = "Hide children waiting under";
                entries[m_Setting.GetOptionDescLocaleID(nameof(EducationSettings.MinWaitDays))] = "In Children without a school place, leaves out children who are still on their first try for a school, or who became school age less than this many months ago. Children who just turned school age or just moved in usually find a seat within the hour, so this keeps the map to the children who are really stuck: those who already failed to find a seat. 1 month (the default) hides the ones that sort themselves out; 0 shows every child without a place. The panel numbers and the tooltip still count everything. Also in the view's panel.";
                entries[m_Setting.GetOptionGroupLocaleID(EducationSettings.kGroupLines)] = "School trip lines";
                entries[m_Setting.GetOptionLabelLocaleID(nameof(EducationSettings.ShowCommuteLines))] = "Show school trip lines";
                entries[m_Setting.GetOptionDescLocaleID(nameof(EducationSettings.ShowCommuteLines))] = "While the Education Planner view is open, clicking an elementary school draws lines to the homes its students live in, and clicking a home draws lines to the schools its children go to. A line's color is the average trip time on the game's clock: green up to about 1 hour, yellow around 2 hours, red 4 hours or more. Children walk or take transit (no bicycles until they're teens), so even a short walk takes a while on the clock. A line's width is the number of children.";
                entries[m_Setting.GetOptionLabelLocaleID(nameof(EducationSettings.AnimateCommuteLines))] = "Animate the lines";
                entries[m_Setting.GetOptionDescLocaleID(nameof(EducationSettings.AnimateCommuteLines))] = "Small arrows drift slowly along the lines, from home to school.";
                entries[m_Setting.GetOptionLabelLocaleID(nameof(EducationSettings.HideBuildingPanel))] = "Keep the building panel closed";
                entries[m_Setting.GetOptionDescLocaleID(nameof(EducationSettings.HideBuildingPanel))] = "While the Education Planner view is open, clicking a building selects it and draws its school trip lines, but the game's building panel stays closed so it doesn't cover the map. Click the same building again to open its panel. Off by default.";
                entries[m_Setting.GetOptionLabelLocaleID(nameof(EducationSettings.MaxCommuteLines))] = "Most lines drawn";
                entries[m_Setting.GetOptionDescLocaleID(nameof(EducationSettings.MaxCommuteLines))] = "Only the busiest routes are drawn, so a big school stays readable. The tooltip says how many routes there are in all.";
                entries[m_Setting.GetOptionLabelLocaleID(nameof(EducationSettings.MinPeople))] = "Hide homes with fewer than";
                entries[m_Setting.GetOptionDescLocaleID(nameof(EducationSettings.MinPeople))] = "On the High school, College, University and Workers tabs, homes with fewer than this many people of the colored kind stay grey, so only the real clusters stand out. A person or two per building is normal for a city. 0 (the default) shows every home. The panel numbers and the tooltip still count everyone. Also in the view's panel.";
                entries[m_Setting.GetOptionLabelLocaleID(nameof(EducationSettings.ShowHoverReadout))] = "Show tooltip readout";
                entries[m_Setting.GetOptionDescLocaleID(nameof(EducationSettings.ShowHoverReadout))] = "While the Education Planner view is open, hovering a home shows its children (in school, without a place, too young), and hovering an elementary school shows its students and seats.";
                entries[m_Setting.GetOptionLabelLocaleID(nameof(EducationSettings.HoverReadoutOnly))] = "Hide other tooltip text";
                entries[m_Setting.GetOptionDescLocaleID(nameof(EducationSettings.HoverReadoutOnly))] = "While the Education Planner view is open, the tooltip shows only the building's address and this mod's lines. The game's other tooltip lines and other mods' lines in the same box are hidden, so the tooltip is shorter. Mods that draw their own separate box are not affected.";

                entries[m_Setting.GetOptionLabelLocaleID(nameof(EducationSettings.ShowPanelTooltips))] = "Show panel tooltips";
                entries[m_Setting.GetOptionDescLocaleID(nameof(EducationSettings.ShowPanelTooltips))] = "The explanations that pop up when the mouse is over the Education Planner panel and its map legend. Turn this off once you know your way around and they're only in the way. Tooltips on buildings have their own option above, and other info views aren't affected.";

                entries[m_Setting.GetOptionLabelLocaleID(nameof(EducationSettings.ResetToDefaults))] = "Reset all settings to defaults";
                entries[m_Setting.GetOptionDescLocaleID(nameof(EducationSettings.ResetToDefaults))] = "Puts every option on this page back to its default value and saves.";
                entries[m_Setting.GetOptionWarningLocaleID(nameof(EducationSettings.ResetToDefaults))] = "Reset all Education Planner Info View settings to their defaults?";

                entries[m_Setting.GetOptionLabelLocaleID(nameof(EducationSettings.GuideColors1))] =
                    "Homes are colored by the number of children living there, not by their share of the residents. A house with 2 children gets a light color, a tower with 300 the strongest. Look for patches of strong color: that's where a new elementary school will fill up fastest. Grey homes have no children of the ticked kind.";
                entries[m_Setting.GetOptionLabelLocaleID(nameof(EducationSettings.GuideColors2))] =
                    "Children without a school place (purple) shows the children old enough for elementary school who aren't in one. All school-age children (blue) shows every child of elementary school age, in school or not: the demand an area has, even where today's schools still cope. Only one of the two can be on at a time.";
                entries[m_Setting.GetOptionLabelLocaleID(nameof(EducationSettings.GuideColors3))] =
                    "Elementary schools go from green (plenty of free seats) through yellow to red (full). They can be shown together with either home mode, so you can see at a glance whether the children near a school can still get in.";
                entries[m_Setting.GetOptionLabelLocaleID(nameof(EducationSettings.GuideMisc1))] =
                    "The game sends a child to elementary school from 10 months old, and the child turns teen at 21 months and leaves school. A teen who hasn't finished elementary school can never go back (the game only lets teens apply to high school and up), so they stay uneducated for life: in a city full of high-level jobs, they may never find work. Children without a place who turn teen within 5 months show as running out of time. The game's own Education view counts the same children as \"eligible\". Homeless families are left out: the game only looks for a school for children and teens whose family has a home, so the panel counts them on their own line (Homeless, can't get a place) on the Elementary and High school tabs.";
                entries[m_Setting.GetOptionLabelLocaleID(nameof(EducationSettings.GuideMisc2))] =
                    "There's no walking-distance bonus in the game: a child looks for a school with a free seat that it can reach within its travel time limit, on foot, by public transport, or by car if the family has one. So a school close to the children, with good paths and transit, helps the most.";
                entries[m_Setting.GetOptionLabelLocaleID(nameof(EducationSettings.GuideMisc7))] =
                    "The Workers tab shows people working in jobs below their education. The employer doesn't mind: a job's output depends on its level, not on who fills it. The worker does: the wage follows the job's level too, so they earn less than they could, and they keep looking for a better job. The fix is more jobs at higher levels (offices, high-tech industry, buildings leveling up), not more schools. Click a workplace to see where its overqualified staff live, or a home to see where its overqualified residents work.";
                entries[m_Setting.GetOptionLabelLocaleID(nameof(EducationSettings.GuideMisc6))] =
                    "High school, college and university each have their own tab at the top of the view's panel, with their own map legend. Schools are colored by how full they are, and homes by how many residents could study at that level but don't. The game's rules: teens and adults who finished elementary school can go to high school; teens who finished high school can go to college; adults who finished high school go to college, or straight to university if they've never failed a try; adults who finished college can go to university. Whether they actually apply is a chance that depends on their well-being, their willingness and whether they work, so the homes show where the potential is, not a waiting list. Students at these levels can fail or drop out; long trips and fees make it more likely.";
                entries[m_Setting.GetOptionLabelLocaleID(nameof(EducationSettings.GuideMisc5))] =
                    "Planning ahead: elementary students keep their seat until they turn teen, even after they've graduated; that's when seats free up. The panel's Next 5 months block shows how many children start needing a seat and how many leave, and the free seats that leaves, so you can build before the schools run full. Hover a home or school for its own numbers.";
                entries[m_Setting.GetOptionLabelLocaleID(nameof(EducationSettings.GuideMisc3))] =
                    "The District bar under the tabs narrows everything to one or more districts: the panel's numbers on every tab, and the map colors. Click it to open the list, which also shows how many people in each district are eligible for each school level: for elementary that's every child of school age, for the others those studying at that level plus those who could but don't (homeless families aren't in the list). Click a name for only that district, or tick several. Homes, schools and workplaces count in the district they stand in, so children living in a district may go to a school in the next one. The choice goes back to the whole city when you load a city. " +
                    "A school assigned to districts only takes children whose home is inside one of them (children living outside any district can't use it). So a green school with purple homes right next to it may simply not serve that area. Hover the school to see whether it's limited to districts.";
                entries[m_Setting.GetOptionLabelLocaleID(nameof(EducationSettings.GuideMisc4))] =
                    "Works alongside Better Education Infoview. Its school capacity labels can be turned off in its own options (Show school capacity overlay) if you want a clearer look at this view's colors.";
            }

            return entries;
        }

        public void Unload()
        {
        }
    }
}
