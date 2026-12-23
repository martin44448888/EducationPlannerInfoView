using Game.Agents;
using Game.Buildings;
using Game.Citizens;
using Game.Common;
using Game.Prefabs;
using Game.Simulation;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Education
{
    /// <summary>Children living in one home building, by where they stand with elementary school.</summary>
    public struct KidCounts
    {
        public int InSchool;      // elementary students
        public int WithoutPlace;  // old enough for elementary school, but not in one
        public int TooYoung;      // children not old enough yet
        public int RunningOut;    // without a place, and only a few days left before they turn teen
        public int MissedTeens;   // teens who never finished elementary school: they can't go back
        public int WaitingLong;   // without a place, and school age for at least MinWaitDays (the map filter)
        public int StartingSoon;  // too young now, school age within the forecast days
        public int LeavingSoon;   // in elementary school, turning teen (and leaving) within the forecast days
        public int NotPassedSoon; // in elementary school, not passed yet, turning teen within kRunningOutDays
        public int LongestWait;   // days of school age of the longest-waiting child without a place

        // Teens and adults who could go to high school (2), college (3) or university (4) by the game's
        // rules but aren't studying (ApplyToSchoolSystem): see KidLookups.CandidateLevel.
        public int Candidates2, Candidates3, Candidates4;
        // Studying at high school, college or university.
        public int Studying2, Studying3, Studying4;
        // Of those, studying at an outside connection: the game lets people go to high school, college
        // and university outside the city when there's no seat for them in it.
        public int Outside2, Outside3, Outside4;

        public int GetCandidates(int level) => level == 2 ? Candidates2 : level == 3 ? Candidates3 : level == 4 ? Candidates4 : 0;
        public int GetStudying(int level) => level == 2 ? Studying2 : level == 3 ? Studying3 : level == 4 ? Studying4 : 0;
        // Workers tab: residents with a job, and those working below their education (overqualified),
        // by their education level (0 uneducated ... 4 highly educated). Far: 2 or more levels below.
        public int Workers, Overqualified, FarBelow, GapSum;
        public int W0, W1, W2, W3, W4;
        public int O0, O1, O2, O3, O4;

        public void AddWorker(int education, int jobLevel)
        {
            Workers++;
            switch (education) { case 0: W0++; break; case 1: W1++; break; case 2: W2++; break; case 3: W3++; break; default: W4++; break; }
            if (education <= jobLevel)
                return;
            Overqualified++;
            GapSum += education - jobLevel;
            if (education - jobLevel >= 2)
                FarBelow++;
            switch (education) { case 0: O0++; break; case 1: O1++; break; case 2: O2++; break; case 3: O3++; break; default: O4++; break; }
        }

        public int GetWorkers(int education) => education == 0 ? W0 : education == 1 ? W1 : education == 2 ? W2 : education == 3 ? W3 : W4;
        public int GetOverqualified(int education) => education == 0 ? O0 : education == 1 ? O1 : education == 2 ? O2 : education == 3 ? O3 : O4;

        public int GetOutside(int level) => level == 2 ? Outside2 : level == 3 ? Outside3 : level == 4 ? Outside4 : 0;

        /// <summary>Old enough for elementary school: in one or not.</summary>
        public int SchoolAge => InSchool + WithoutPlace;
        public int Children => InSchool + WithoutPlace + TooYoung;
    }

    /// <summary>One school's seats, with its upgrades (extra wings) included.</summary>
    public struct SchoolSeats
    {
        public bool IsElementary;
        public int Level;           // 1 elementary, 2 high school, 3 college, 4 university (0 = not a school)
        public float DropoutRisk;   // the game's average chance a student fails or drops out (its "Dropout rate")
        public int Students;
        public int Capacity;        // offered seats: the building's seats scaled by its efficiency, as the game does
        public int FullCapacity;    // the building's seats (with wings), as its panel shows them
        public float Efficiency;
        public bool Working; // false while the game has it shut down (no power, no budget, ...): offers no seats
        public int Districts; // districts it's limited to; 0 = takes kids from anywhere
        public int LeavingSoon; // students turning teen (and leaving) within the forecast days

        public int Free => math.max(0, Capacity - Students);
        public float Fill => Capacity > 0 ? (float)Students / Capacity : 1f;
    }

    /// <summary>
    /// The data needed to count kids and seats, shared by the map colors, the panel numbers and the
    /// tooltip, so all three always agree. Follows the game's own rules:
    /// a child applies to elementary school from 10 days old (ApplyToSchoolSystem), and the game's
    /// Education view counts the same kids as "eligible" (EducationInfoviewUISystem): living in the
    /// city (moved in, not tourists, not moving away) and alive.
    /// </summary>
    public struct KidLookups
    {
        /// <summary>Age in days at which the game sends a child to elementary school.</summary>
        public const int kElementaryMinAgeInDays = 10;

        /// <summary>
        /// Age in days at which a child becomes a teen (AgingSystem.GetTeenAgeLimitInDays) and leaves
        /// elementary school. A teen who hasn't finished it can never go back: the game only lets teens
        /// apply to high school and up, so they stay uneducated for life.
        /// </summary>
        public static int TeenAgeInDays => Game.Simulation.AgingSystem.GetTeenAgeLimitInDays();

        /// <summary>Kids without a place this close to turning teen count as running out of time.</summary>
        public const int kRunningOutDays = 5;

        /// <summary>
        /// How far ahead the panel looks. Ages are exact, so this part is certain: who turns 10 days old
        /// (starts needing a seat) and who turns teen (leaves school) within these days. Elementary
        /// students keep their seat until they turn teen, even after they've graduated (GraduationSystem
        /// only sends students of higher levels home when they graduate), so turning teen is the only
        /// regular way an elementary seat frees up.
        /// </summary>
        public const int kForecastDays = 5;

        /// <summary>Map filter: children without a place count only after this many days of school age.</summary>
        public int MinWaitDays;

        [ReadOnly] public ComponentLookup<Household> Households;
        [ReadOnly] public ComponentLookup<TouristHousehold> Tourists;
        [ReadOnly] public ComponentLookup<CommuterHousehold> Commuters;
        [ReadOnly] public ComponentLookup<MovingAway> MovingAway;
        [ReadOnly] public BufferLookup<HouseholdCitizen> Members;
        [ReadOnly] public ComponentLookup<Citizen> Citizens;
        [ReadOnly] public ComponentLookup<Game.Citizens.Student> Students;
        [ReadOnly] public ComponentLookup<HealthProblem> Health;

        [ReadOnly] public ComponentLookup<PrefabRef> Prefabs;
        [ReadOnly] public ComponentLookup<SchoolData> SchoolData;
        [ReadOnly] public BufferLookup<InstalledUpgrade> Upgrades;
        [ReadOnly] public BufferLookup<Efficiency> Efficiency;
        [ReadOnly] public BufferLookup<Game.Buildings.Student> SchoolStudents;
        [ReadOnly] public BufferLookup<Game.Areas.ServiceDistrict> ServiceDistricts;
        [ReadOnly] public ComponentLookup<Game.Buildings.School> SchoolState;
        [ReadOnly] public ComponentLookup<SchoolSeekerCooldown> SeekerCooldowns;
        [ReadOnly] public ComponentLookup<Game.Objects.OutsideConnection> OutsideConnections;
        [ReadOnly] public ComponentLookup<Worker> Workers;
        [ReadOnly] public BufferLookup<Game.Companies.Employee> Employees;
        [ReadOnly] public ComponentLookup<Building> Buildings;
        [ReadOnly] public BufferLookup<Game.Net.ServiceCoverage> Coverage;

        [ReadOnly] public ComponentLookup<Game.Areas.CurrentDistrict> Districts;

        // The districts picked in the panel (DistrictFilter); off = the whole city.
        public bool DistrictsOn;
        public bool NoDistrictPicked;
        public FixedList4096Bytes<Entity> PickedDistricts;

        public int Today;

        // "Walking distance to Elementary School" in a home's happiness panel (see SchoolDistance).
        // Filled in by SchoolDistanceParams on the main thread; off while the game hasn't unlocked it.
        public bool DistanceOn;
        public float DistanceMultiplier;
        public float DistanceNeutral;
        public int DistanceBase;

        public static KidLookups Create(SystemBase system, int today)
        {
            return new KidLookups
            {
                Households = system.GetComponentLookup<Household>(true),
                Tourists = system.GetComponentLookup<TouristHousehold>(true),
                Commuters = system.GetComponentLookup<CommuterHousehold>(true),
                MovingAway = system.GetComponentLookup<MovingAway>(true),
                Members = system.GetBufferLookup<HouseholdCitizen>(true),
                Citizens = system.GetComponentLookup<Citizen>(true),
                Students = system.GetComponentLookup<Game.Citizens.Student>(true),
                Health = system.GetComponentLookup<HealthProblem>(true),
                Prefabs = system.GetComponentLookup<PrefabRef>(true),
                SchoolData = system.GetComponentLookup<SchoolData>(true),
                Upgrades = system.GetBufferLookup<InstalledUpgrade>(true),
                Efficiency = system.GetBufferLookup<Efficiency>(true),
                SchoolStudents = system.GetBufferLookup<Game.Buildings.Student>(true),
                ServiceDistricts = system.GetBufferLookup<Game.Areas.ServiceDistrict>(true),
                SchoolState = system.GetComponentLookup<Game.Buildings.School>(true),
                SeekerCooldowns = system.GetComponentLookup<SchoolSeekerCooldown>(true),
                OutsideConnections = system.GetComponentLookup<Game.Objects.OutsideConnection>(true),
                Workers = system.GetComponentLookup<Worker>(true),
                Employees = system.GetBufferLookup<Game.Companies.Employee>(true),
                Buildings = system.GetComponentLookup<Building>(true),
                Coverage = system.GetBufferLookup<Game.Net.ServiceCoverage>(true),
                Districts = system.GetComponentLookup<Game.Areas.CurrentDistrict>(true),
                DistrictsOn = DistrictFilter.Active,
                NoDistrictPicked = DistrictFilter.NoDistrict,
                PickedDistricts = DistrictFilter.Picked,
                Today = today,
            };
        }

        /// <summary>The district a building stands in, or Entity.Null: the one the game uses for policies and services.</summary>
        public Entity DistrictOf(Entity building) =>
            Districts.TryGetComponent(building, out Game.Areas.CurrentDistrict current) ? current.m_District : Entity.Null;

        /// <summary>True if the building counts with the districts picked in the panel (always, with none picked).</summary>
        public bool InDistrict(Entity building)
        {
            if (!DistrictsOn)
                return true;
            Entity district = DistrictOf(building);
            if (district == Entity.Null)
                return NoDistrictPicked;
            for (int i = 0; i < PickedDistricts.Length; i++)
            {
                if (PickedDistricts[i] == district)
                    return true;
            }
            return false;
        }

        /// <summary>
        /// The "Walking distance to Elementary School" value of a home's happiness panel, worked out the
        /// way the panel does it (BuildingHappiness.GetResidentialBuildingHappinessFactors): the
        /// elementary school coverage on the home's street, compared with the game's neutral level,
        /// times the average number of children per household. Homes without children get 0: the game
        /// only applies this to children's well-being (CitizenHappinessSystem), and well-being also
        /// decides how fast they graduate.
        /// </summary>
        public int SchoolDistance(Entity building, DynamicBuffer<Renter> renters, out int children)
        {
            children = 0;
            if (!DistanceOn || !Buildings.HasComponent(building))
                return 0;
            int households = 0;
            for (int r = 0; r < renters.Length; r++)
            {
                Entity household = renters[r].m_Renter;
                if (!Members.HasBuffer(household))
                    continue;
                households++;
                DynamicBuffer<HouseholdCitizen> members = Members[household];
                for (int c = 0; c < members.Length; c++)
                {
                    Entity citizen = members[c].m_Citizen;
                    if (Citizens.HasComponent(citizen) && Citizens[citizen].GetAge() == CitizenAge.Child)
                        children++;
                }
            }
            if (households == 0 || children == 0)
                return 0;
            Building b = Buildings[building];
            float coverage = Coverage.HasBuffer(b.m_RoadEdge)
                ? Game.Net.NetUtils.GetServiceCoverage(Coverage[b.m_RoadEdge], Game.Net.CoverageService.Education, b.m_CurvePosition)
                : 0f;
            int bonus = (int)math.round(DistanceMultiplier * (coverage - DistanceNeutral));
            return (int)math.round((float)children / households * bonus / 2f) - DistanceBase;
        }

        /// <summary>Query for the in-game day, needed for the children's age.</summary>
        public static EntityQuery CreateTimeQuery(SystemBase system) =>
            system.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<TimeData>());

        /// <summary>Today's in-game day number, the same way the game works out ages.</summary>
        public static int GetToday(EntityQuery timeQuery, SimulationSystem simulation)
        {
            if (timeQuery.IsEmptyIgnoreFilter)
                return 0;
            return TimeSystem.GetDay(simulation.frameIndex, timeQuery.GetSingleton<TimeData>());
        }

        /// <summary>
        /// Homeless families can't send their children to school: the game only looks for a school for
        /// children whose family rents a home (ApplyToSchoolSystem). Counts the school-age ones.
        /// </summary>
        public int CountHomelessSchoolAge(DynamicBuffer<HouseholdCitizen> members)
        {
            int count = 0;
            for (int m = 0; m < members.Length; m++)
            {
                Entity citizen = members[m].m_Citizen;
                if (!Citizens.TryGetComponent(citizen, out Citizen data) || (data.m_State & CitizenFlags.ValidCitizen) == 0)
                    continue;
                if (Health.TryGetComponent(citizen, out HealthProblem health) && CitizenUtils.IsDead(health))
                    continue;
                if (data.GetAge() == CitizenAge.Child && !Students.HasComponent(citizen) && Today - data.m_BirthDay >= kElementaryMinAgeInDays)
                    count++;
            }
            return count;
        }

        /// <summary>
        /// The same for high school: teens of homeless families who finished elementary school but
        /// aren't studying. The game would let them apply to high school if their family had a home.
        /// </summary>
        public int CountHomelessHighSchoolAge(DynamicBuffer<HouseholdCitizen> members)
        {
            int count = 0;
            for (int m = 0; m < members.Length; m++)
            {
                Entity citizen = members[m].m_Citizen;
                if (!Citizens.TryGetComponent(citizen, out Citizen data) || (data.m_State & CitizenFlags.ValidCitizen) == 0)
                    continue;
                if (Health.TryGetComponent(citizen, out HealthProblem health) && CitizenUtils.IsDead(health))
                    continue;
                if (data.GetAge() == CitizenAge.Teen && data.GetEducationLevel() == 1 && !Students.HasComponent(citizen))
                    count++;
            }
            return count;
        }

        /// <summary>The kids living in a building, from its renters (households; companies are skipped).</summary>
        public KidCounts CountHome(DynamicBuffer<Renter> renters)
        {
            KidCounts counts = default;
            for (int r = 0; r < renters.Length; r++)
            {
                Entity household = renters[r].m_Renter;
                if (!Households.TryGetComponent(household, out Household data))
                    continue;
                if ((data.m_Flags & HouseholdFlags.MovedIn) == 0 || (data.m_Flags & HouseholdFlags.Tourist) != 0
                    || Tourists.HasComponent(household) || Commuters.HasComponent(household) || MovingAway.HasComponent(household))
                    continue;
                if (!Members.TryGetBuffer(household, out DynamicBuffer<HouseholdCitizen> members))
                    continue;
                for (int m = 0; m < members.Length; m++)
                    AddCitizen(ref counts, members[m].m_Citizen);
            }
            return counts;
        }

        private void AddCitizen(ref KidCounts counts, Entity citizen)
        {
            if (!Citizens.TryGetComponent(citizen, out Citizen data) || (data.m_State & CitizenFlags.ValidCitizen) == 0)
                return;
            if (Health.TryGetComponent(citizen, out HealthProblem health) && CitizenUtils.IsDead(health))
                return;
            int days = Today - data.m_BirthDay;
            // Working below their education: the job's level is what the employer asked for.
            if (Workers.TryGetComponent(citizen, out Worker worker))
                counts.AddWorker(data.GetEducationLevel(), worker.m_Level);
            if (Students.TryGetComponent(citizen, out Game.Citizens.Student student))
            {
                bool outside = OutsideConnections.HasComponent(student.m_School);
                if (student.m_Level == 2) { counts.Studying2++; if (outside) counts.Outside2++; }
                else if (student.m_Level == 3) { counts.Studying3++; if (outside) counts.Outside3++; }
                else if (student.m_Level == 4) { counts.Studying4++; if (outside) counts.Outside4++; }
                if (student.m_Level == 1)
                {
                    counts.InSchool++;
                    if (days >= TeenAgeInDays - kForecastDays)
                        counts.LeavingSoon++;
                    // Passing is a daily chance, mostly down to well-being. A student who turns teen
                    // without passing leaves with no education, as stuck as one who never had a place.
                    if (data.GetEducationLevel() == 0 && days >= TeenAgeInDays - kRunningOutDays)
                        counts.NotPassedSoon++;
                }
                return;
            }
            CitizenAge age = data.GetAge();
            if (age == CitizenAge.Teen || age == CitizenAge.Adult)
            {
                if (age == CitizenAge.Teen && data.GetEducationLevel() == 0)
                    counts.MissedTeens++;
                switch (CandidateLevel(data, age))
                {
                    case 2: counts.Candidates2++; break;
                    case 3: counts.Candidates3++; break;
                    case 4: counts.Candidates4++; break;
                }
                return;
            }
            if (age != CitizenAge.Child)
                return;
            if (days >= kElementaryMinAgeInDays)
            {
                counts.WithoutPlace++;
                if (days >= TeenAgeInDays - kRunningOutDays)
                    counts.RunningOut++;
                int waited = days - kElementaryMinAgeInDays;
                // With the filter on, a child counts only after a failed search for a school: the game
                // marks that with a cooldown before the next try. Children who just turned school age,
                // or just moved in, usually find a seat on their first try within the hour.
                if (MinWaitDays == 0 || (waited >= MinWaitDays && SeekerCooldowns.HasComponent(citizen)))
                    counts.WaitingLong++;
                counts.LongestWait = math.max(counts.LongestWait, waited);
            }
            else
            {
                counts.TooYoung++;
                if (days >= kElementaryMinAgeInDays - kForecastDays)
                    counts.StartingSoon++;
            }
        }

        /// <summary>
        /// The school level a teen or adult who isn't studying could apply to, by the game's rules
        /// (ApplyToSchoolSystem), or 0: the level after their education; an adult with high school and
        /// no failed tries goes straight to university; teens only to high school or college; adults
        /// to high school and up; after 3 failed tries no more college or university. Whether they
        /// actually apply is a chance (well-being, willingness, having a job), which isn't counted here.
        /// </summary>
        public static int CandidateLevel(Citizen data, CitizenAge age)
        {
            int level = data.GetEducationLevel() + 1;
            int failed = data.GetFailedEducationCount();
            if (failed == 0 && age == CitizenAge.Adult && level == 3)
                level = 4;
            bool allowed = (age == CitizenAge.Teen && level >= 2 && level < 4) || (age == CitizenAge.Adult && level >= 2 && level <= 4);
            if (level >= 3 && failed >= 3)
                allowed = false;
            return allowed ? level : 0;
        }

        /// <summary>
        /// The employees of a workplace (the building's own staff for city services, and its tenant
        /// companies' staff), and how many of them work below their education.
        /// </summary>
        public KidCounts CountWorkplace(Entity building, DynamicBuffer<Renter> renters, bool hasRenters)
        {
            KidCounts counts = default;
            AddEmployees(ref counts, building);
            if (hasRenters)
            {
                for (int r = 0; r < renters.Length; r++)
                    AddEmployees(ref counts, renters[r].m_Renter);
            }
            return counts;
        }

        private void AddEmployees(ref KidCounts counts, Entity provider)
        {
            if (!Employees.TryGetBuffer(provider, out DynamicBuffer<Game.Companies.Employee> employees))
                return;
            for (int e = 0; e < employees.Length; e++)
            {
                if (Citizens.TryGetComponent(employees[e].m_Worker, out Citizen citizen))
                    counts.AddWorker(citizen.GetEducationLevel(), employees[e].m_Level);
            }
        }

        /// <summary>A school's students and seats, with installed upgrades added, as the game counts them.</summary>
        public SchoolSeats CountSchool(Entity building)
        {
            SchoolSeats seats = default;
            if (!Prefabs.TryGetComponent(building, out PrefabRef prefab) || !SchoolData.TryGetComponent(prefab.m_Prefab, out SchoolData data))
                return seats;
            if (Upgrades.TryGetBuffer(building, out DynamicBuffer<InstalledUpgrade> upgrades))
                UpgradeUtils.CombineStats(ref data, upgrades, ref Prefabs, ref SchoolData);
            seats.IsElementary = data.m_EducationLevel == 1;
            seats.Level = data.m_EducationLevel;
            if (SchoolState.TryGetComponent(building, out Game.Buildings.School state))
                seats.DropoutRisk = state.m_AverageFailProbability;
            seats.FullCapacity = data.m_StudentCapacity;
            // When looking for a seat, the game offers only the seats a school can run at its current
            // efficiency, up to all of them (CitizenPathfindSetup): at 60% a 1,000-seat school takes 600.
            seats.Efficiency = BuildingUtils.GetEfficiency(building, ref Efficiency);
            seats.Capacity = (int)math.round(data.m_StudentCapacity * math.min(1f, seats.Efficiency));
            if (SchoolStudents.TryGetBuffer(building, out DynamicBuffer<Game.Buildings.Student> students))
            {
                seats.Students = students.Length;
                for (int i = 0; i < students.Length; i++)
                {
                    if (seats.IsElementary && Citizens.TryGetComponent(students[i].m_Student, out Citizen student)
                        && Today - student.m_BirthDay >= TeenAgeInDays - kForecastDays)
                        seats.LeavingSoon++;
                }
            }
            seats.Working = seats.Efficiency != 0f;
            seats.Districts = ServiceDistricts.TryGetBuffer(building, out DynamicBuffer<Game.Areas.ServiceDistrict> districts) ? districts.Length : 0;
            return seats;
        }
    }

    /// <summary>
    /// The game's settings behind "Walking distance to Elementary School", read on the main thread
    /// and handed to KidLookups.SchoolDistance.
    /// </summary>
    public struct SchoolDistanceParams
    {
        // Index of the education factor in the game's HappinessFactorParameterData buffer
        // (BuildingHappiness uses happinessFactorParameters[13] for it).
        private const int kEducationFactor = 13;

        private EntityQuery m_Factors;
        private EntityQuery m_Citizen;
        private EntityQuery m_Education;

        public static SchoolDistanceParams Create(SystemBase system)
        {
            return new SchoolDistanceParams
            {
                m_Factors = system.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<HappinessFactorParameterData>()),
                m_Citizen = system.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<CitizenHappinessParameterData>()),
                m_Education = system.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<EducationParameterData>()),
            };
        }

        public void Fill(EntityManager em, ref KidLookups lookups)
        {
            lookups.DistanceOn = false;
            if (m_Factors.IsEmptyIgnoreFilter || m_Citizen.IsEmptyIgnoreFilter || m_Education.IsEmptyIgnoreFilter)
                return;
            DynamicBuffer<HappinessFactorParameterData> factors = em.GetBuffer<HappinessFactorParameterData>(m_Factors.GetSingletonEntity(), true);
            if (factors.Length <= kEducationFactor)
                return;
            HappinessFactorParameterData factor = factors[kEducationFactor];
            // Not shown in the panel until the game unlocks it, and no bonus while education is locked.
            if (IsLocked(em, factor.m_LockedEntity) || IsLocked(em, m_Education.GetSingleton<EducationParameterData>().m_EducationServicePrefab))
                return;
            CitizenHappinessParameterData data = m_Citizen.GetSingleton<CitizenHappinessParameterData>();
            lookups.DistanceOn = true;
            lookups.DistanceMultiplier = data.m_EducationWellbeingMultiplier;
            lookups.DistanceNeutral = data.m_NeutralEducation;
            lookups.DistanceBase = factor.m_BaseLevel;
        }

        private static bool IsLocked(EntityManager em, Entity entity) =>
            entity != Entity.Null && em.HasComponent<Locked>(entity) && em.IsComponentEnabled<Locked>(entity);
    }
}
