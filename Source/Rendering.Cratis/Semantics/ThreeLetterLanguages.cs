// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Frozen;

namespace Cratis.Stage.Rendering.Cratis.Semantics;

/// <summary>
/// The three-letter language codes that are another spelling of a two-letter language.
/// </summary>
/// <remarks>
/// Source: the language aliases of Unicode CLDR 48 (<c language="xml">languageAlias</c> in its supplemental metadata)
/// whose replacement is a two-letter ISO 639-1 language: the ISO 639-2 and 639-3 codes of those languages and the
/// members of their macrolanguages. It is the mapping <c language="javascript">Intl.getCanonicalLocales</c> applies,
/// which is how Arc's localization tells one language from another. The table is embedded rather than read from the
/// host's culture data, so every host plans the same application.
/// </remarks>
internal static class ThreeLetterLanguages
{
    const string Aliases =
        "aar>aa abk>ab adp>dz afr>af aka>ak alb>sq als>sq amh>am ara>ar arb>ar arg>an arm>hy asm>as ava>av ave>ae aym>ay " +
        "ayr>ay aze>az azj>az bak>ba bam>bm baq>eu bel>be ben>bn bis>bi bod>bo bos>bs bre>br bul>bg bur>my cat>ca ces>cs " +
        "cha>ch che>ce chi>zh chu>cu chv>cv cls>sa cmn>zh cor>kw cos>co cre>cr cwd>cr cym>cy cze>cs dan>da deu>de div>dv " +
        "drh>mn dut>nl dzo>dz ekk>et ell>el eng>en epo>eo esk>ik est>et eus>eu ewe>ee fao>fo fas>fa fat>ak fij>fj fin>fi " +
        "fra>fr fre>fr fry>fy fuc>ff ful>ff gaz>om geo>ka ger>de gla>gd gle>ga glg>gl glv>gv gre>el grn>gn gug>gn guj>gu " +
        "hat>ht hau>ha heb>he her>hz hin>hi hmo>ho hrv>hr hun>hu hye>hy ibo>ig ice>is ido>io iii>ii ike>iu iku>iu ile>ie " +
        "ina>ia ind>id ipk>ik isl>is ita>it jav>jv jaw>jv jpn>ja kal>kl kan>kn kas>ks kat>ka kau>kr kaz>kk khk>mn khm>km " +
        "kik>ki kin>rw kir>ky kmr>ku knc>kr kng>kg kom>kv kon>kg kor>ko kpv>kv kua>kj kur>ku lao>lo lat>la lav>lv lim>li " +
        "lin>ln lit>lt ltz>lb lub>lu lug>lg lvs>lv mac>mk mah>mh mal>ml mao>mi mar>mr may>ms mkd>mk mlg>mg mlt>mt mol>ro " +
        "mon>mn mri>mi msa>ms mya>my nau>na nav>nv nbl>nr nde>nd ndo>ng nep>ne nld>nl nno>nn nob>nb nor>no npi>ne nya>ny " +
        "oci>oc ojg>oj oji>oj ori>or orm>om ory>or oss>os pan>pa pbu>ps per>fa pes>fa pli>pi plt>mg pol>pl por>pt prp>gu " +
        "pus>ps que>qu quz>qu roh>rm ron>ro rum>ro run>rn rus>ru sag>sg san>sa scc>sr scr>hr sin>si slk>sk slo>sk slv>sl " +
        "sme>se smo>sm sna>sn snd>sd som>so sot>st spa>es sqi>sq src>sc srd>sc srp>sr ssw>ss sun>su swa>sw swe>sv swh>sw " +
        "tah>ty tam>ta tat>tt tel>te tgk>tg tha>th tib>bo tir>ti ton>to tsn>tn tso>ts tuk>tk tur>tr twi>ak uig>ug ukr>uk " +
        "urd>ur uzb>uz uzn>uz ven>ve vie>vi vol>vo wel>cy wln>wa wol>wo xho>xh ydd>yi yid>yi yor>yo zha>za zho>zh zsm>ms " +
        "zul>zu zyb>za";

    static readonly FrozenDictionary<string, string> _twoLetter = Aliases
        .Split(' ')
        .Select(alias => alias.Split('>'))
        .ToFrozenDictionary(alias => alias[0], alias => alias[1], StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Gets the two-letter language a three-letter code is another spelling of.
    /// </summary>
    /// <param name="language">The language subtag.</param>
    /// <returns>The two-letter language, or null when the subtag is not such a code.</returns>
    internal static string? TwoLetter(string language) => _twoLetter.GetValueOrDefault(language);
}
