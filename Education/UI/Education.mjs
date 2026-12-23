/*!
 * Cities: Skylines II UI Module
 *
 * Id: Education
 * Author: martin4444
 * Version: 0.1.0
 * Dependencies:
 */

// Hand-written UI module (no build step). The game provides React and its own UI libraries on
// window. Draws the summary at the top of the Education Planner info view panel, above the map legend.
const React = window.React;
const api = window["cs2/api"];
const ui = window["cs2/ui"];

// Must match EducationStatsSystem.kGroup on the C# side.
const kGroup = "EducationPlanner";
const kPanels = "game-ui/game/components/infoviews/active-infoview-panel/";

// White graduation-cap-with-schoolbook glyph for the top-left button, embedded so it shows at once.
const kIconView = "data:image/svg+xml;base64,PHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9IjAgMCAzMiAzMiIgd2lkdGg9IjMyIiBoZWlnaHQ9IjMyIj48ZGVmcz48bWFzayBpZD0iY3V0Ij48cmVjdCB3aWR0aD0iMzIiIGhlaWdodD0iMzIiIGZpbGw9IiNmZmYiLz48cmVjdCB4PSIxNi41IiB5PSIxNS41IiB3aWR0aD0iMTUiIGhlaWdodD0iMTUiIHJ4PSIyLjUiIGZpbGw9IiMwMDAiLz48L21hc2s+PG1hc2sgaWQ9ImJrIj48cmVjdCB3aWR0aD0iMzIiIGhlaWdodD0iMzIiIGZpbGw9IiNmZmYiLz48cmVjdCB4PSIyMC4zIiB5PSIxNy41IiB3aWR0aD0iMSIgaGVpZ2h0PSIxMSIgZmlsbD0iIzAwMCIvPjxyZWN0IHg9IjIxLjMiIHk9IjI2LjIiIHdpZHRoPSI4LjciIGhlaWdodD0iMS4zIiBmaWxsPSIjMDAwIi8+PC9tYXNrPjwvZGVmcz48ZyBmaWxsPSIjZmZmIj48ZyBtYXNrPSJ1cmwoI2N1dCkiPjxwYXRoIGQ9Ik0xNCAzIEwyOCA5LjUgTDE0IDE2IEwwLjUgOS41IFoiLz48cGF0aCBkPSJNNiAxMyBWMTkuNSBDNiAyMiAxMCAyNCAxNCAyNCBDMTggMjQgMjIgMjIgMjIgMTkuNSBWMTMgTDE0IDE2LjggWiIvPjxwYXRoIGZpbGw9Im5vbmUiIHN0cm9rZT0iI2ZmZiIgc3Ryb2tlLXdpZHRoPSIxLjIiIGQ9Ik0yNC41IDExIFYxOCIvPjxjaXJjbGUgY3g9IjI0LjUiIGN5PSIxOC44IiByPSIxLjQiLz48L2c+PHJlY3QgeD0iMTguNSIgeT0iMTcuNSIgd2lkdGg9IjExLjUiIGhlaWdodD0iMTEiIHJ4PSIxLjMiIG1hc2s9InVybCgjYmspIi8+PC9nPjwvc3ZnPg==";
const kWarn = "#ffb21e";

const viewOpen$ = api.bindValue(kGroup, "viewOpen", false);
const hasData$ = api.bindValue(kGroup, "hasData", false);
const stat = (name) => api.bindValue(kGroup, name, 0);
const inSchool$ = stat("inSchool");
const withoutPlace$ = stat("withoutPlace");
const tooYoung$ = stat("tooYoung");
const homesWithout$ = stat("homesWithout");
const mostInOneHome$ = stat("mostInOneHome");
const schools$ = stat("schools");
const students$ = stat("students");
const seats$ = stat("seats");
const fullSchools$ = stat("fullSchools");
const closedSchools$ = stat("closedSchools");
const runningOut$ = stat("runningOut");
const missedTeens$ = stat("missedTeens");
const farHomes$ = stat("farHomes");
const farChildren$ = stat("farChildren");
const startingSoon$ = stat("startingSoon");
const leavingSoon$ = stat("leavingSoon");
const notPassedSoon$ = stat("notPassedSoon");
const homeless$ = stat("homelessChildren");
const kForecastDays = 5; // KidLookups.kForecastDays
const kBad = "#ff6b5e";

// Game components, looked up once the registry is available (see register).
let Label = null;
let Section = null;
let Space = null;
let Scrollable = null;

// Whole numbers with thousands separators; from 100,000 up they're shortened (523k, 1.24M) so rows
// in very large cities still fit on one line.
function num(n) {
    const v = Math.round(n);
    const a = Math.abs(v);
    if (a >= 999500) return (v / 1e6).toFixed(a >= 1e7 ? 1 : 2) + "M";
    if (a >= 1e5) return Math.round(v / 1e3) + "k";
    return String(v).replace(/\B(?=(\d{3})+(?!\d))/g, ",");
}

function row(key, text, right, color) {
    // Always keep a gap between the label and its value, even when a long row is squeezed.
    const style = { paddingLeft: "12rem", textAlign: "right" };
    if (color) style.color = color;
    const value = React.createElement("span", { style: style }, right);
    return Label
        ? React.createElement(Label, { key: key, small: true, text: text, rightText: value })
        : React.createElement("div", { key: key, style: { display: "flex", justifyContent: "space-between" } }, text, value);
}

// Section heading in the style of the game's own "MAP LEGEND" heading, so each block reads as its own.
function heading(key, text, right) {
    const style = { textTransform: "uppercase", opacity: 0.75, letterSpacing: "0.5rem", fontSize: "0.9em" };
    const t = React.createElement("span", { style: style }, text);
    return Label
        ? React.createElement(Label, { key: key, text: t, rightText: right })
        : React.createElement("div", { key: key }, t, right);
}

// "Show panel tooltips" in the options. Always true while another info view is open.
const panelTooltips$ = api.bindValue(kGroup, "panelTooltips", true);

// The game's panel section, with its tooltip left out when panel tooltips are switched off.
function TipSection(props) {
    const show = api.useValue(panelTooltips$);
    return React.createElement(Section, { disableFocus: true, tooltip: show ? props.tooltip : undefined }, props.children);
}

function section(key, tooltip, rows) {
    return Section
        ? React.createElement(TipSection, { key: key, tooltip: tooltip }, rows)
        : React.createElement("div", { key: key }, rows);
}

function SummarySection(props) {
    const filtered = props.filtered;
    const hasData = api.useValue(hasData$);
    const inSchool = api.useValue(inSchool$);
    const withoutPlace = api.useValue(withoutPlace$);
    const tooYoung = api.useValue(tooYoung$);
    const homesWithout = api.useValue(homesWithout$);
    const mostInOneHome = api.useValue(mostInOneHome$);
    const schools = api.useValue(schools$);
    const students = api.useValue(students$);
    const seats = api.useValue(seats$);
    const fullSchools = api.useValue(fullSchools$);
    const closedSchools = api.useValue(closedSchools$);
    const runningOut = api.useValue(runningOut$);
    const missedTeens = api.useValue(missedTeens$);
    const startingSoon = api.useValue(startingSoon$);
    const leavingSoon = api.useValue(leavingSoon$);
    const notPassedSoon = api.useValue(notPassedSoon$);
    const homeless = api.useValue(homeless$);
    const farHomes = api.useValue(farHomes$);
    const farChildren = api.useValue(farChildren$);
    if (!hasData) {
        return null;
    }

    // Children
    const kids = [];
    kids.push(heading("h1", "Children of school age", num(inSchool + withoutPlace)));
    kids.push(row("inSchool", "In elementary school", num(inSchool)));
    if (notPassedSoon > 0) {
        kids.push(row("notPassed", "Not graduated yet, turning teen soon", num(notPassedSoon), kBad));
    }
    kids.push(row("without", "Without a school place", num(withoutPlace), withoutPlace > 0 ? kWarn : null));
    if (withoutPlace > 0) {
        kids.push(row("runningOut", "Running out of time", num(runningOut), runningOut > 0 ? kBad : null));
        kids.push(row("homesWithout", "Homes with children waiting", num(homesWithout)));
    }
    if (homeless > 0) {
        kids.push(row("homeless", "Homeless, can't get a place", num(homeless), kBad));
    }
    kids.push(row("tooYoung", "Too young for school yet", num(tooYoung)));
    kids.push(row("missedTeens", "Teens who missed elementary school", num(missedTeens), missedTeens > 0 ? kBad : null));
    const kidsTooltip = "Children living in your city, counted the same way as the map colors and the tooltip. Of school age: old enough for elementary school (10 months and up), in one or not. Not graduated yet, turning teen soon: students who haven't graduated from elementary school and turn teen within 5 months; graduating is a daily chance that depends mostly on well-being, and a teen who hasn't graduated stays uneducated for life. Without a school place: of school age but not in a school; the game keeps looking for a school with a free seat they can reach in time. Running out of time: children without a place who turn teen within 5 months. Homeless: school-age children of homeless families; the game only looks for a school for children whose family has a home. Too young: children who'll need a place soon. Teens who missed elementary school: teens living here with no education (some may have moved in like that).";

    // Schools
    const free = Math.max(0, seats - students);
    const sch = [];
    sch.push(heading("h2", "Elementary seats taken", num(students) + " of " + num(seats)));
    sch.push(row("free", "Free seats", num(free), free < withoutPlace ? kWarn : null));
    if (filtered && schools === 0) {
        sch.push(row("noschool", "No elementary school in the picked districts", ""));
    }
    if (schools > 0) {
        sch.push(row("full", "Full schools", num(fullSchools) + " of " + num(schools)));
    }
    if (closedSchools > 0) {
        sch.push(row("closed", "Schools not working", num(closedSchools), kWarn));
    }
    if (farHomes > 0) {
        // Homes whose happiness panel shows a negative "Walking distance to Elementary School".
        sch.push(row("far", "Buildings too far from a school", num(farHomes), kWarn));
        sch.push(row("farChildren", "Children living there", num(farChildren), kWarn));
    }
    const schTooltip = "Elementary schools that are working, with their extra wings. Seats are the ones the game actually offers: a school running below 100% (staff, budget, power, water...) takes students only up to that share of its seats, and one the game has shut down offers none. Free seats turns orange when there are fewer of them than children waiting. Seats are city-wide: a free seat across town doesn't help a child who can't get there in time. Buildings too far from a school: residential buildings whose happiness panel shows a negative \"Walking distance to Elementary School\", which lowers the well-being of every child living there (of any age) and slows their graduation; tick Far from elementary school in the legend to see them.";

    // The next few days: ages are exact, so who starts needing a seat and who leaves is certain.
    // Elementary students keep their seat until they turn teen, so that's when seats free up.
    const then = free + leavingSoon - startingSoon - withoutPlace;
    const fc = [];
    fc.push(heading("h3", "Next " + kForecastDays + " months", null));
    fc.push(row("starting", "Starting school age", "+" + num(startingSoon)));
    fc.push(row("leaving", "Leaving school (turning teen)", "\u2212" + num(leavingSoon)));
    // With districts picked and no school inside them, the children go to school elsewhere: there are
    // no seats here to work out an estimate for.
    if (!filtered || schools > 0) {
        fc.push(then >= 0
            ? row("then", filtered ? "Free seats here then (estimate)" : "Free seats then (estimate)", num(then))
            : row("then", filtered ? "Seats short here then (estimate)" : "Seats short then (estimate)", num(-then), kBad));
    }
    const fcTooltip = "Children turning 10 months old start needing a seat; students turning teen leave school (elementary students keep their seat until then, even after graduating). Free seats then = free seats now, plus the seats freed, minus the new children and the children already waiting. It leaves out families moving in or out, so it's an estimate.";

    return React.createElement(React.Fragment, null,
        section("kids", kidsTooltip + (filtered ? kHomesHere : ""), kids),
        section("schools", schTooltip + (filtered ? kSchoolsHere : ""), sch),
        section("forecast", fcTooltip + (filtered ? " With districts picked: new children living in them, against the seats of the schools standing in them. Children can also go to a school in another district, so a shortage here isn't always a problem." : ""), fc));
}

// ---------------------------------------------------------------------------
// Sliders right in the panel, so they can be tuned while watching the map (the options page pauses
// the game). Same settings as on the options page, and saved the same way.
// ---------------------------------------------------------------------------
function PanelSlider(props) {
    const value = api.useValue(props.binding);
    const bar = React.useRef(null);
    const last = React.useRef(value);
    last.current = value;
    const range = props.max - props.min;

    const setFromX = (clientX) => {
        const el = bar.current;
        if (!el) return;
        const r = el.getBoundingClientRect();
        const t = r.width > 0 ? Math.min(1, Math.max(0, (clientX - r.left) / r.width)) : 0;
        const v = props.min + Math.round(t * range / props.step) * props.step;
        if (v !== last.current) {
            last.current = v;
            api.trigger(kGroup, props.trigger, v);
        }
    };
    const onMouseDown = (e) => {
        if (e.button !== undefined && e.button !== 0) return;
        setFromX(e.clientX);
        const move = (ev) => setFromX(ev.clientX);
        const up = () => {
            window.removeEventListener("mousemove", move);
            window.removeEventListener("mouseup", up);
        };
        window.addEventListener("mousemove", move);
        window.addEventListener("mouseup", up);
    };

    const pct = Math.min(100, Math.max(0, 100 * (value - props.min) / range));
    const track = React.createElement("div", {
        ref: bar,
        onMouseDown: onMouseDown,
        style: { position: "relative", height: "18rem", cursor: "pointer", marginTop: "4rem", marginBottom: "2rem" },
    },
        // track
        React.createElement("div", { style: {
            position: "absolute", left: 0, right: 0, top: "7rem", height: "4rem", borderRadius: "2rem",
            backgroundColor: "rgba(255,255,255,0.25)",
        } }),
        // filled part
        React.createElement("div", { style: {
            position: "absolute", left: 0, width: pct + "%", top: "7rem", height: "4rem", borderRadius: "2rem",
            backgroundColor: "#8ccdf2",
        } }),
        // knob
        React.createElement("div", { style: {
            position: "absolute", left: pct + "%", marginLeft: "-8rem", top: "1rem", width: "16rem", height: "16rem",
            borderRadius: "8rem", backgroundColor: "#ffffff", boxShadow: "0 0 3rem rgba(0,0,0,0.5)",
        } }));

    return [row(props.id, props.label, props.format(value)), React.createElement(React.Fragment, { key: props.id + "Track" }, track)];
}

const fullKids$ = api.bindValue(kGroup, "fullKids", 40);
const minWait$ = api.bindValue(kGroup, "minWait", 1);
const minPeople$ = api.bindValue(kGroup, "minPeople", 0);

// Remounted (by its key) whenever the tab changes, so its hooks always run in the same order.
function SlidersSection(props) {
    const elementary = !props.tab;
    const sliders = [PanelSlider({
        id: "fullKids", binding: fullKids$, trigger: "setFullKids", min: 5, max: 200, step: 5,
        label: "Homes: strongest color at", format: (v) => num(v) + (elementary ? " children" : " people"),
    })];
    if (!elementary) {
        sliders.push(PanelSlider({
            id: "minPeople", binding: minPeople$, trigger: "setMinPeople", min: 0, max: 20, step: 1,
            label: "Hide homes with fewer than", format: (v) => v > 0 ? (v === 1 ? "1 person" : v + " people") : "off",
        }));
    }
    if (elementary) {
        sliders.push(PanelSlider({
            id: "minWait", binding: minWait$, trigger: "setMinWait", min: 0, max: 10, step: 1,
            label: "Hide children waiting under", format: (v) => v > 0 ? (v === 1 ? "1 month" : v + " months") : "off",
        }));
    }
    const children = [].concat.apply([], sliders);
    const tooltip = elementary
        ? "Homes: strongest color at: how many children in one home building give the strongest color. Any child at all already shows a clear color; raise it in a city of towers so only the really big clusters stand out. Hide children waiting under: in Children without a school place, leaves out children still on their first try for a school, or who became school age less than this many months ago. Children who just turned school age or just moved in usually find a seat within the hour, so this keeps the map to the children who already failed to find one. Off shows every child without a place. The numbers above and the tooltip still count everything. Both are also on the options page."
        : "Homes: strongest color at: how many people in one home building give the strongest color (the same setting as on the Elementary tab). Hide homes with fewer than: homes with only a person or two stay grey, so only the real clusters stand out; that's normal churn in any city. The panel numbers and the tooltip still count everyone. Both are also on the options page.";
    return Section
        ? React.createElement(TipSection, { tooltip: tooltip }, children)
        : React.createElement("div", null, children);
}

// ---------------------------------------------------------------------------
// Tabs: Elementary, High school, College, University. Each shows its own numbers here, and the
// C# side switches the map legend to that tab's modes (EducationColorSystem.ApplyTab).
// ---------------------------------------------------------------------------
const tab$ = api.bindValue(kGroup, "tab", 0);
const kTabNames = ["Elementary", "High school", "College", "University", "Workers"];
const kWorkersTab = 4;

function TabBar() {
    const tab = api.useValue(tab$);
    const buttons = kTabNames.map((name, i) => {
        const selected = i === tab;
        return React.createElement("div", {
            key: "tab" + i,
            onClick: () => { if (!selected) api.trigger(kGroup, "setTab", i); },
            style: {
                flex: "1 1 0", textAlign: "center", cursor: "pointer", padding: "6rem 1rem 5rem 1rem",
                borderRadius: "4rem", fontSize: "0.82em", whiteSpace: "nowrap",
                backgroundColor: selected ? "rgba(140,205,242,0.28)" : "rgba(255,255,255,0.06)",
                color: selected ? "#ffffff" : "rgba(255,255,255,0.7)",
                borderBottom: selected ? "2rem solid #8ccdf2" : "2rem solid transparent",
                marginLeft: i > 0 ? "3rem" : 0,
            },
        }, name);
    });
    const bar = React.createElement("div", { style: { display: "flex", width: "100%" } }, buttons);
    return Section
        ? React.createElement(TipSection, { tooltip: "Pick a school level, or Workers for people in jobs below their education. The numbers below and the map legend switch with it." }, bar)
        : bar;
}

// ---------------------------------------------------------------------------
// District picker under the tabs: the whole city, or any number of districts. The C# side
// (DistrictFilter) then counts and colors only what's inside them. Opened, it's also a table of the
// people at, or able to go to, each school level, district by district.
// ---------------------------------------------------------------------------
const districts$ = api.bindValue(kGroup, "districts", []);
const kHomesHere = " With districts picked: people living in them only.";
const kSchoolsHere = " With districts picked: schools standing in them only. Their students may live in other districts, and people living here may go to school in another district.";
const kColumns = ["Elem.", "High", "College", "Univ."];
const kRowHeight = 24, kMostRows = 9; // more districts than this scroll

function DistrictPicker(props) {
    const districts = props.districts;
    const [open, setOpen] = React.useState(false);
    const [sort, setSort] = React.useState(0); // 0 = by name, 1-4 = most people at that level first
    const picked = districts.filter((d) => d.on);
    const any = districts.length > 0;
    const accent = "#8ccdf2";
    const dim = "rgba(255,255,255,0.65)";

    const cell = (key, text, width, style, onClick) => React.createElement("div", {
        key: key, onClick: onClick,
        style: Object.assign({ width: width + "rem", flexShrink: 0, textAlign: "right", whiteSpace: "nowrap" }, style),
    }, text);
    const box = (on, onClick) => React.createElement("div", {
        key: "box", onClick: onClick,
        style: { width: "26rem", height: "100%", flexShrink: 0, display: "flex", alignItems: "center", paddingLeft: "4rem", cursor: "pointer" },
    }, React.createElement("div", { style: {
        width: "14rem", height: "14rem", borderRadius: "2rem", display: "flex", alignItems: "center", justifyContent: "center",
        borderWidth: "1.5rem", borderStyle: "solid", borderColor: on ? accent : "rgba(255,255,255,0.6)",
    } }, on ? React.createElement("div", { style: { width: "8rem", height: "8rem", borderRadius: "1rem", backgroundColor: accent } }) : null));
    const line = (key, on, onBox, onName, name, cells) => React.createElement("div", {
        key: key,
        style: {
            display: "flex", alignItems: "center", height: kRowHeight + "rem", width: "100%", borderRadius: "3rem", paddingRight: "4rem",
            backgroundColor: on ? "rgba(140,205,242,0.18)" : "transparent",
        },
    }, box(on, onBox), React.createElement("div", {
        key: "name", onClick: onName,
        style: { flex: "1 1 0", minWidth: 0, cursor: "pointer", overflow: "hidden", textOverflow: "ellipsis", whiteSpace: "nowrap" },
    }, name), cells);

    const label = picked.length === 0 ? (any ? "Whole city" : "No districts in this city")
        : picked.length <= 2 ? picked.map((d) => d.name).join(", ") : picked.length + " picked";
    const header = React.createElement("div", {
        key: "header",
        onClick: () => { if (any) setOpen(!open); },
        style: {
            display: "flex", alignItems: "center", width: "100%", padding: "5rem 8rem", borderRadius: "4rem",
            cursor: any ? "pointer" : "default",
            backgroundColor: picked.length > 0 ? "rgba(140,205,242,0.28)" : "rgba(255,255,255,0.06)",
        },
    },
        React.createElement("div", { key: "t", style: { flexShrink: 0, color: dim, marginRight: "10rem" } }, "District"),
        React.createElement("div", { key: "v", style: {
            flex: "1 1 0", minWidth: 0, textAlign: "right", overflow: "hidden", textOverflow: "ellipsis", whiteSpace: "nowrap",
            color: any ? "#ffffff" : dim,
        } }, label),
        // A small arrow, drawn: down when closed, up when open.
        any ? React.createElement("svg", { key: "a", viewBox: "0 0 10 10", style: { width: "10rem", height: "10rem", marginLeft: "8rem", flexShrink: 0 } },
            React.createElement("path", { d: open ? "M1 7 L5 3 L9 7" : "M1 3 L5 7 L9 3", fill: "none", stroke: "#ffffff", strokeWidth: "1.6" })) : null);

    let list = null;
    if (open && any) {
        // Outside any district always stays last.
        const sorted = districts.slice();
        if (sort > 0) {
            const key = "l" + sort;
            sorted.sort((a, b) => (a.id < 0 ? 1 : 0) - (b.id < 0 ? 1 : 0) || b[key] - a[key]);
        }
        const width = (i) => i === 2 ? 52 : 46;
        const rows = sorted.map((d) => line("d" + d.id, d.on,
            () => api.trigger(kGroup, "toggleDistrict", d.id),
            () => api.trigger(kGroup, "onlyDistrict", d.id),
            d.name,
            kColumns.map((c, i) => cell("c" + i, num(d["l" + (i + 1)]), width(i), { color: i === props.tab ? "#ffffff" : dim }))));
        const scrolls = rows.length > kMostRows && Scrollable;
        const gap = scrolls ? 16 : 0; // room for the scroll bar
        const body = scrolls
            ? React.createElement(Scrollable, { key: "rows", vertical: true, style: { height: kMostRows * kRowHeight + "rem" } },
                React.createElement("div", { style: { paddingRight: gap + "rem" } }, rows))
            : React.createElement("div", { key: "rows", style: { paddingRight: gap + "rem" } }, rows);
        const title = (key, text, w, by) => cell(key, text, w,
            { cursor: "pointer", color: sort === by ? accent : dim }, () => setSort(by));
        list = React.createElement("div", { key: "list", style: { width: "100%", marginTop: "4rem", fontSize: "0.85em" } },
            React.createElement("div", { key: "titles", style: { display: "flex", alignItems: "center", height: kRowHeight + "rem", width: "100%", paddingRight: (gap + 4) + "rem" } },
                React.createElement("div", {
                    key: "name", onClick: () => setSort(0),
                    style: { flex: "1 1 0", minWidth: 0, paddingLeft: "4rem", cursor: "pointer", color: sort === 0 ? accent : dim },
                }, "Name"),
                kColumns.map((c, i) => title("h" + i, c, width(i), i + 1))),
            React.createElement("div", { key: "all", style: { paddingRight: gap + "rem" } },
                line("whole", picked.length === 0, () => api.trigger(kGroup, "wholeCity"), () => api.trigger(kGroup, "wholeCity"), "Whole city",
                    kColumns.map((c, i) => cell("c" + i, num(districts.reduce((n, d) => n + d["l" + (i + 1)], 0)), width(i), { color: i === props.tab ? "#ffffff" : dim })))),
            body);
    }
    const tooltip = "Pick one or more districts: the numbers on every tab and the map colors then cover only what's inside them. Click a name for only that district, or tick several. The columns count the people living there who are eligible for each school level; click a title to sort.";
    return section("districts", tooltip, [header, list]);
}

// High school, college or university: the essentials.
const levelStat = (level, name) => stat("l" + level + name);
const homelessTeens$ = stat("homelessTeens");
const levelStats = [2, 3, 4].map((level) => ({
    schools: levelStat(level, "schools"), students: levelStat(level, "students"), seats: levelStat(level, "seats"),
    full: levelStat(level, "fullSchools"), closed: levelStat(level, "closedSchools"),
    candidates: levelStat(level, "candidates"), residents: levelStat(level, "residentsStudying"), risk: levelStat(level, "dropoutRisk"),
    outside: levelStat(level, "studyingOutside"),
}));

function LevelSection(props) {
    const level = props.level;
    const filtered = props.filtered;
    const b = levelStats[level - 2];
    const hasData = api.useValue(hasData$);
    const schools = api.useValue(b.schools);
    const students = api.useValue(b.students);
    const seats = api.useValue(b.seats);
    const full = api.useValue(b.full);
    const closed = api.useValue(b.closed);
    const candidates = api.useValue(b.candidates);
    const residents = api.useValue(b.residents);
    const risk = api.useValue(b.risk);
    const outside = api.useValue(b.outside);
    const homelessTeens = api.useValue(homelessTeens$);
    if (!hasData) {
        return null;
    }
    const name = kTabNames[level - 1];
    const lower = name.toLowerCase();

    const sch = [];
    sch.push(heading("lh1", name + " seats taken", num(students) + " of " + num(seats)));
    sch.push(row("lfree", "Free seats", num(Math.max(0, seats - students))));
    if (filtered && schools === 0) {
        sch.push(row("lnoschool", "No " + lower + " in the picked districts", ""));
    }
    if (schools > 0) {
        sch.push(row("lfull", "Full buildings", num(full) + " of " + num(schools)));
    }
    if (closed > 0) {
        sch.push(row("lclosed", "Not working", num(closed), kWarn));
    }
    if (students > 0) {
        const pct = risk / students / 10;
        sch.push(row("lrisk", "Dropout rate (average)", (Math.round(pct * 10) / 10) + "%", pct >= 25 ? kWarn : null));
    }

    const res = [];
    res.push(heading("lh2", "Residents", null));
    res.push(row("lres", "Studying at " + lower, num(residents)));
    if (outside > 0) {
        res.push(row("lout", "Of them outside the city", num(outside), kWarn));
    }
    res.push(row("lcand", "Could go to " + lower + " but don't", num(candidates)));
    if (level === 2 && homelessTeens > 0) {
        res.push(row("lhomeless", "Homeless, can't get a place", num(homelessTeens), kBad));
    }

    const schTooltip = "All " + lower + " buildings that are working, with their extra wings. Seats are the ones the game actually offers: a building running below 100% takes students only up to that share of its seats. Dropout rate: the game's own estimate of how many students fail or drop out, averaged over all students (the same number as in a building's panel); long trips and fees push it up.";
    const resTooltip = "Residents of your city. Could go but don't: teens and adults who could study at this level by the game's rules but aren't studying. Whether they apply is a chance that depends on their well-being, their willingness and whether they work, so not all of them will. Of them outside the city: residents who go to a school at an outside connection (highway, rail, harbour or airport), which the game allows when there's no seat for them in the city; click the connection to see where they live. Homeless (high school only): teens of homeless families who finished elementary school but aren't studying; the game only looks for a school for teens whose family has a home. They aren't in the count above. The students above count your own schools only; some of them may come from outside the city.";
    return React.createElement(React.Fragment, null,
        section("lsch", schTooltip + (filtered ? kSchoolsHere : ""), sch),
        section("lres", resTooltip + (filtered ? kHomesHere : ""), res));
}

// Workers tab: residents working in jobs below their education, by education level.
const kEduNames = ["Uneducated", "Poorly educated", "Educated", "Well educated", "Highly educated"];
const workers$ = [0, 1, 2, 3, 4].map((e) => stat("workers" + e));
const over$ = [0, 1, 2, 3, 4].map((e) => stat("over" + e));
const farBelow$ = stat("farBelow");
const staffed$ = stat("workplacesStaffed");
const mostlyOver$ = stat("workplacesMostlyOver");

function pct(part, whole) {
    return whole > 0 ? (Math.round(1000 * part / whole) / 10) + "%" : "0%";
}

function WorkersSection(props) {
    const filtered = props.filtered;
    const hasData = api.useValue(hasData$);
    const workers = workers$.map((b) => api.useValue(b));
    const over = over$.map((b) => api.useValue(b));
    const farBelow = api.useValue(farBelow$);
    const staffed = api.useValue(staffed$);
    const mostlyOver = api.useValue(mostlyOver$);
    if (!hasData) {
        return null;
    }
    const allWorkers = workers.reduce((a, b) => a + b, 0);
    const allOver = over.reduce((a, b) => a + b, 0);

    const rows = [];
    rows.push(heading("wh1", "Working below their education", num(allOver) + " of " + num(allWorkers)));
    // Uneducated workers can't be below their level: listed, muted, so the row isn't missing.
    if (workers[0] > 0) {
        rows.push(row("we0", React.createElement("span", { style: { opacity: 0.6 } }, kEduNames[0]),
            React.createElement("span", { style: { opacity: 0.6 } }, num(workers[0]) + " working  ·  no lower jobs")));
    }
    for (let e = 1; e < 5; e++) {
        if (workers[e] === 0) continue;
        rows.push(row("we" + e, kEduNames[e], num(over[e]) + " of " + num(workers[e]) + "  ·  " + pct(over[e], workers[e]),
            over[e] * 2 > workers[e] ? kWarn : null));
    }
    rows.push(row("wfar", "2 or more levels below", num(farBelow), farBelow > 0 ? kWarn : null));

    const jobs = [];
    jobs.push(heading("wh2", "Workplaces", null));
    jobs.push(row("wmost", "Mostly overqualified staff", num(mostlyOver) + " of " + num(staffed)));

    const tooltip = "Residents with a job, by their education: how many work in a job below it, like a highly educated cim in an educated-level job. 2 or more levels below: for example a well educated cim in a poorly educated job. The employer doesn't mind, but the worker earns the lower job's wage and keeps looking for a better one. More jobs at higher levels help, not more schools.";
    const jobsTooltip = "Workplaces with staff, and those where more than half of the staff work below their education.";
    return React.createElement(React.Fragment, null,
        section("wres", tooltip + (filtered ? kHomesHere : ""), rows),
        section("wjobs", jobsTooltip + (filtered ? " With districts picked: workplaces standing in them only; their staff may live elsewhere." : ""), jobs));
}

function PlannerPanel() {
    const tab = api.useValue(tab$);
    const districts = api.useValue(districts$) || [];
    const filtered = districts.some((d) => d.on);
    return React.createElement(React.Fragment, null,
        React.createElement(TabBar, { key: "tabs" }),
        React.createElement(DistrictPicker, { key: "districts", tab: tab, districts: districts }),
        tab === 0
            ? React.createElement(SummarySection, { key: "summary", filtered: filtered })
            : tab === kWorkersTab
                ? React.createElement(WorkersSection, { key: "workers", filtered: filtered })
                : React.createElement(LevelSection, { key: "level" + tab, level: tab + 1, filtered: filtered }),
        React.createElement(SlidersSection, { key: "sliders" + tab, tab: tab }));
}

// Inserts `extra` just before the element whose className contains `cls` (the map legend block),
// cloning the elements on the way down. Returns { node, done }.
function insertBefore(node, cls, extra) {
    if (!node || typeof node !== "object" || !node.props) {
        return { node: node, done: false };
    }
    const isTarget = (c) => c && c.props && typeof c.props.className === "string" && c.props.className.indexOf(cls) >= 0;
    const children = node.props.children;

    if (Array.isArray(children)) {
        const at = children.findIndex(isTarget);
        if (at >= 0) {
            const list = children.slice();
            list.splice(at, 0, extra);
            return { node: React.cloneElement(node, { children: list }), done: true };
        }
        for (let i = 0; i < children.length; i++) {
            const r = insertBefore(children[i], cls, extra);
            if (r.done) {
                const list = children.slice();
                list[i] = r.node;
                return { node: React.cloneElement(node, { children: list }), done: true };
            }
        }
    } else if (children && typeof children === "object") {
        if (isTarget(children)) {
            return { node: React.cloneElement(node, { children: [extra, children] }), done: true };
        }
        const r = insertBefore(children, cls, extra);
        if (r.done) {
            return { node: React.cloneElement(node, { children: r.node }), done: true };
        }
    }
    return { node: node, done: false };
}

// ---------------------------------------------------------------------------
// Optional button in the top-left row (off by default, see the options).
// ---------------------------------------------------------------------------
const showButton$ = api.bindValue(kGroup, "showTopButton", false);

function EducationButton() {
    const open = api.useValue(viewOpen$);
    const show = api.useValue(showButton$);
    if (!show || !ui) {
        return null;
    }
    return React.createElement(
        ui.Tooltip,
        { tooltip: "Education Planner info view" },
        React.createElement(ui.Button, {
            variant: "floating",
            src: kIconView,
            selected: open,
            onSelect: () => api.trigger(kGroup, "toggleView"),
        })
    );
}

// ---------------------------------------------------------------------------
// Optional tooltip filter: while the view is open, only the address and this mod's lines are shown
// in the tooltip group that holds them; every other line (the game's own, other mods') is left out.
// ---------------------------------------------------------------------------
const hoverReadoutOnly$ = api.bindValue(kGroup, "hoverReadoutOnly", false);
const isOurLine = (item) => item && typeof item.path === "string" && item.path.indexOf("EducationPlannerLine") >= 0;
// The game's building name / address line is kept as the heading.
const isKeptLine = (item) => isOurLine(item) || (item && item.path === "raycastName");

function registerTooltipFilter(moduleRegistry) {
    try {
        moduleRegistry.extend("game-ui/common/tooltip/tooltip-renderer/tooltip-renderer.tsx", "BoundTooltipGroup",
            (Original) => (props) => {
                const only = api.useValue(hoverReadoutOnly$);
                const items = props.children;
                if (only && Array.isArray(items) && items.some(isOurLine))
                    return React.createElement(Original, { ...props, children: items.filter(isKeptLine) });
                return React.createElement(Original, props);
            });
    } catch (e) {
        console.error("[Education] Could not hook the hover tooltips:", e);
    }
}

// While the view is open, optionally keep the game's building panel closed when a building is
// clicked (a second click on it opens the panel after all; see EducationUISystem). The selection
// itself stays, with its map pin and school trip lines; only the panel is hidden.
const hideBuildingPanel$ = api.bindValue(kGroup, "hideBuildingPanel", false);

function registerBuildingPanelHider(moduleRegistry) {
    // The panel component itself can't be replaced, but the hook that decides whether it's shown
    // can. Returning false keeps it closed, and the info view panel stays expanded.
    try {
        moduleRegistry.extend("game-ui/game/components/selected-info-panel/selected-info-panel.tsx", "useSelectedInfoPanelVisible",
            (original) => () => {
                // Always call both hooks, in the same order, whatever the result.
                const visible = original();
                const hide = api.useValue(hideBuildingPanel$);
                return hide ? false : visible;
            });
    } catch (e) {
        console.error("[Education] Could not hook the building panel:", e);
    }
}

// The map legend's own tooltips follow the same option (only in this view, see panelTooltips$).
function registerLegendTooltips(moduleRegistry) {
    try {
        moduleRegistry.extend(kPanels + "components/infomode-item/infomode-item.tsx", "InfomodeItem", (Original) => (props) => {
            const show = api.useValue(panelTooltips$);
            const result = Original(props);
            return show || !result || !result.props || !result.props.tooltip
                ? result
                : React.cloneElement(result, { tooltip: undefined });
        });
    } catch (e) {
        console.error("[Education] Could not hook the legend tooltips:", e);
    }
}

const register = (moduleRegistry) => {
    registerLegendTooltips(moduleRegistry);
    // The row of floating buttons at the top left of the screen, where other mods put theirs.
    moduleRegistry.append("GameTopLeft", EducationButton);
    registerTooltipFilter(moduleRegistry);
    registerBuildingPanelHider(moduleRegistry);
    registerSummary(moduleRegistry);
};

function registerSummary(moduleRegistry) {
    try {
        Label = moduleRegistry.get(kPanels + "components/labels/labels.tsx", "InfoviewPanelLabel") || null;
        Section = moduleRegistry.get(kPanels + "components/sections/infoview-panel-section.tsx", "InfoviewPanelSection") || null;
        Scrollable = moduleRegistry.get("game-ui/common/scrolling/scrollable.tsx", "Scrollable") || null;
        Space = moduleRegistry.get(kPanels + "components/infoview-panel-space.tsx", "InfoviewPanelSpace") || null;
        const classes = moduleRegistry.get(kPanels + "active-infoview-panel.module.scss", "classes");
        const legendClass = classes && classes.infomodesPanel;
        if (!legendClass) {
            console.warn("[Education] Info view panel layout not found; the summary is disabled.");
            return;
        }

        moduleRegistry.extend(kPanels + "active-infoview-panel.tsx", "ActiveInfoviewPanel", (Original) => (props) => {
            const open = api.useValue(viewOpen$);
            const result = Original(props);
            if (!open || !result) {
                return result;
            }
            const extra = React.createElement(PlannerPanel, { key: "education-panel" });
            return insertBefore(result, legendClass, extra).node;
        });
    } catch (e) {
        console.error("[Education] Could not add the panel summary:", e);
    }
}

export const hasCSS = false;
export default register;
