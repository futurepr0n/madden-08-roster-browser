using Madden08.API.Domain;

namespace Madden08.API.TDB.Table;

internal record PlayerTable : ITable<Player>
{
    private const string TABLE = "PLAY";
    private const string ID = "PGID";
    private const string FIRSTNAME = "PFNA";
    private const string LASTNAME = "PLNA";
    private const string TEAM = "TGID";
    private const string POSITION = "PPOS";
    private const string AGE = "PAGE";
    private const string COLLEGE = "PCOL";
    private const string MORALE = "PMOR";
    private const string ALLSTAR = "PFPB";
    private const string ICON = "PICN";
    private const string TOTALSALARY = "PTSA";
    private const string TOTALBONUS = "PSBO";
    private const string JERSEYNUMBER = "PJEN";
    private const string SALARYYEAR1 = "PSA0";
    private const string SALARYYEAR2 = "PSA1";
    private const string SALARYYEAR3 = "PSA2";
    private const string SALARYYEAR4 = "PSA3";
    private const string SALARYYEAR5 = "PSA4";
    private const string SALARYYEAR6 = "PSA5";
    private const string SALARYYEAR7 = "PSA6";
    private const string BONUSYEAR1 = "PSB0";
    private const string BONUSYEAR2 = "PSB1";
    private const string BONUSYEAR3 = "PSB2";
    private const string BONUSYEAR4 = "PSB3";
    private const string BONUSYEAR5 = "PSB4";
    private const string BONUSYEAR6 = "PSB5";
    private const string BONUSYEAR7 = "PSB6";
    private const string CONTRACTLENGTH = "PCON";
    private const string CONTRACTLEFT = "PCYL";
    private const string YEARSPRO = "PYRP";
    private const string TENDENCY = "PTEN";
    private const string DRAFTROUND = "PDRO";
    private const string DRAFTPICK = "PDPI";
    private const string HEIGHT = "PHGT";
    private const string WEIGHT = "PWGT";
    private const string OVR = "POVR";
    private const string SPD = "PSPD";
    private const string STR = "PSTR";
    private const string AWR = "PAWR";
    private const string AGI = "PAGI";
    private const string ACC = "PACC";
    private const string CTH = "PCTH";
    private const string CAR = "PCAR";
    private const string JMP = "PJMP";
    private const string BTK = "PBTK";
    private const string TAK = "PTAK";
    private const string THP = "PTHP";
    private const string THA = "PTHA";
    private const string PBK = "PPBK";
    private const string RBK = "PRBK";
    private const string KPW = "PKPW";
    private const string KAC = "PKAC";
    private const string STA = "PSTA";
    private const string INJ = "PINJ";
    private const string IMP = "PIMP";
    private const string TGH = "PTGH";
    private const string KIR = "PKIR";
    private const string PRIMARYROLE = "PROL";
    private const string SECONDARYROLE = "PRL2";
    private const string PORTRAITINDEX = "PSXP";

    private const int MoneyFactor = 10000;

    public string Name => TABLE;

    public Player Load(TableRecord record) => new(
        Record: record.Record,
        Id: record.TryGetInt(ID),
        FirstName: record.TryGetString(FIRSTNAME) ?? "",
        LastName: record.TryGetString(LASTNAME) ?? "",
        Position: (PlayerPosition)record.TryGetInt(POSITION),
        DraftInformation: new PlayerDraftInformation(
            College: (College)record.TryGetInt(COLLEGE),
            Round: record.TryGetInt(DRAFTROUND),
            Pick: record.TryGetInt(DRAFTPICK)
        ),
        Age: record.TryGetInt(AGE),
        Height: record.TryGetInt(HEIGHT),
        Weight: record.TryGetInt(WEIGHT),
        YearsPro: record.TryGetInt(YEARSPRO),
        Morale: record.TryGetInt(MORALE),
        ProBowler: record.TryGetInt(ALLSTAR) > 0,
        Icon: record.TryGetInt(ICON) > 0,
        TeamId: record.TryGetInt(TEAM),
        Contract: new PlayerContract(
            TotalSalary: record.TryGetInt(TOTALSALARY) * MoneyFactor,
            TotalBonus: record.TryGetInt(TOTALBONUS) * MoneyFactor,
            Length: record.TryGetInt(CONTRACTLENGTH),
            YearsLeft: record.TryGetInt(CONTRACTLEFT),
            Salaries:
            [
                new PlayerSalary(Year: 1, Salary: record.TryGetInt(SALARYYEAR1) * MoneyFactor, Bonus: record.TryGetInt(BONUSYEAR1) * MoneyFactor),
                new PlayerSalary(Year: 2, Salary: record.TryGetInt(SALARYYEAR2) * MoneyFactor, Bonus: record.TryGetInt(BONUSYEAR2) * MoneyFactor),
                new PlayerSalary(Year: 3, Salary: record.TryGetInt(SALARYYEAR3) * MoneyFactor, Bonus: record.TryGetInt(BONUSYEAR3) * MoneyFactor),
                new PlayerSalary(Year: 4, Salary: record.TryGetInt(SALARYYEAR4) * MoneyFactor, Bonus: record.TryGetInt(BONUSYEAR4) * MoneyFactor),
                new PlayerSalary(Year: 5, Salary: record.TryGetInt(SALARYYEAR5) * MoneyFactor, Bonus: record.TryGetInt(BONUSYEAR5) * MoneyFactor),
                new PlayerSalary(Year: 6, Salary: record.TryGetInt(SALARYYEAR6) * MoneyFactor, Bonus: record.TryGetInt(BONUSYEAR6) * MoneyFactor),
                new PlayerSalary(Year: 7, Salary: record.TryGetInt(SALARYYEAR7) * MoneyFactor, Bonus: record.TryGetInt(BONUSYEAR7) * MoneyFactor),
            ]
        ),
        JerseyNumber: record.TryGetInt(JERSEYNUMBER),
        PrimaryRole: record.TryGetInt(PRIMARYROLE),
        SecondaryRole: record.TryGetInt(SECONDARYROLE),
        PortraitId: record.TryGetInt(PORTRAITINDEX) + 1,
        Attributes: new PlayerAttributes(
            OVR: record.TryGetInt(OVR),
            SPD: record.TryGetInt(SPD),
            STR: record.TryGetInt(STR),
            AWR: record.TryGetInt(AWR),
            AGI: record.TryGetInt(AGI),
            ACC: record.TryGetInt(ACC),
            CTH: record.TryGetInt(CTH),
            CAR: record.TryGetInt(CAR),
            JMP: record.TryGetInt(JMP),
            BTK: record.TryGetInt(BTK),
            TAK: record.TryGetInt(TAK),
            THP: record.TryGetInt(THP),
            THA: record.TryGetInt(THA),
            PBK: record.TryGetInt(PBK),
            RBK: record.TryGetInt(RBK),
            KPW: record.TryGetInt(KPW),
            KAC: record.TryGetInt(KAC),
            STA: record.TryGetInt(STA),
            INJ: record.TryGetInt(INJ),
            IMP: record.TryGetInt(IMP),
            TGH: record.TryGetInt(TGH),
            KR: record.TryGetInt(KIR)
        )
    );

    public void Save(Player item, TableRecord record)
    {
        // Identity / bio
        record.SetString(FIRSTNAME, item.FirstName);
        record.SetString(LASTNAME, item.LastName);
        record.SetInt(POSITION, (int)item.Position);
        record.SetInt(AGE, item.Age);
        record.SetInt(HEIGHT, item.Height);
        record.SetInt(WEIGHT, item.Weight);
        record.SetInt(YEARSPRO, item.YearsPro);
        record.SetInt(JERSEYNUMBER, item.JerseyNumber);
        record.SetInt(MORALE, item.Morale);
        record.SetInt(ALLSTAR, item.ProBowler ? 1 : 0);
        record.SetInt(ICON, item.Icon ? 1 : 0);
        record.SetInt(TEAM, item.TeamId);

        // Draft
        record.SetInt(COLLEGE, (int)item.DraftInformation.College);
        record.SetInt(DRAFTROUND, item.DraftInformation.Round);
        record.SetInt(DRAFTPICK, item.DraftInformation.Pick);

        // Contract
        record.SetInt(TOTALSALARY, item.Contract.TotalSalary / MoneyFactor);
        record.SetInt(TOTALBONUS, item.Contract.TotalBonus / MoneyFactor);
        record.SetInt(CONTRACTLENGTH, item.Contract.Length);
        record.SetInt(CONTRACTLEFT, item.Contract.YearsLeft);

        var year1 = item.Contract.GetSalary(1);
        var year2 = item.Contract.GetSalary(2);
        var year3 = item.Contract.GetSalary(3);
        var year4 = item.Contract.GetSalary(4);
        var year5 = item.Contract.GetSalary(5);
        var year6 = item.Contract.GetSalary(6);
        var year7 = item.Contract.GetSalary(7);

        record.SetInt(SALARYYEAR1, year1.Salary / MoneyFactor);
        record.SetInt(SALARYYEAR2, year2.Salary / MoneyFactor);
        record.SetInt(SALARYYEAR3, year3.Salary / MoneyFactor);
        record.SetInt(SALARYYEAR4, year4.Salary / MoneyFactor);
        record.SetInt(SALARYYEAR5, year5.Salary / MoneyFactor);
        record.SetInt(SALARYYEAR6, year6.Salary / MoneyFactor);
        record.SetInt(SALARYYEAR7, year7.Salary / MoneyFactor);

        record.SetInt(BONUSYEAR1, year1.Bonus / MoneyFactor);
        record.SetInt(BONUSYEAR2, year2.Bonus / MoneyFactor);
        record.SetInt(BONUSYEAR3, year3.Bonus / MoneyFactor);
        record.SetInt(BONUSYEAR4, year4.Bonus / MoneyFactor);
        record.SetInt(BONUSYEAR5, year5.Bonus / MoneyFactor);
        record.SetInt(BONUSYEAR6, year6.Bonus / MoneyFactor);
        record.SetInt(BONUSYEAR7, year7.Bonus / MoneyFactor);

        // Attributes
        record.SetInt(OVR, item.Attributes.OVR);
        record.SetInt(SPD, item.Attributes.SPD);
        record.SetInt(STR, item.Attributes.STR);
        record.SetInt(AWR, item.Attributes.AWR);
        record.SetInt(AGI, item.Attributes.AGI);
        record.SetInt(ACC, item.Attributes.ACC);
        record.SetInt(CTH, item.Attributes.CTH);
        record.SetInt(CAR, item.Attributes.CAR);
        record.SetInt(JMP, item.Attributes.JMP);
        record.SetInt(BTK, item.Attributes.BTK);
        record.SetInt(TAK, item.Attributes.TAK);
        record.SetInt(THP, item.Attributes.THP);
        record.SetInt(THA, item.Attributes.THA);
        record.SetInt(PBK, item.Attributes.PBK);
        record.SetInt(RBK, item.Attributes.RBK);
        record.SetInt(KPW, item.Attributes.KPW);
        record.SetInt(KAC, item.Attributes.KAC);
        record.SetInt(STA, item.Attributes.STA);
        record.SetInt(INJ, item.Attributes.INJ);
        record.SetInt(IMP, item.Attributes.IMP);
        record.SetInt(TGH, item.Attributes.TGH);
        record.SetInt(KIR, item.Attributes.KR);
    }
}