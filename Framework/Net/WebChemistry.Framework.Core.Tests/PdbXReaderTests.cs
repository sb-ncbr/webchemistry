namespace WebChemistry.Framework.Core.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using WebChemistry.Framework.Core;
    using WebChemistry.Framework.Core.Pdb;
    using Xunit;

    /// <summary>
    /// What the PDBx/mmCIF reader does with files that lack columns or values.
    /// </summary>
    public class PdbXReaderTests
    {
        // Two residues, a ligand and a water. The author names and numbers all differ from the label ones.
        static readonly string[] Columns =
        {
            "group_PDB", "id", "type_symbol", "label_atom_id", "label_alt_id", "label_comp_id", "label_asym_id", "label_entity_id", "label_seq_id",
            "Cartn_x", "Cartn_y", "Cartn_z", "auth_atom_id", "auth_comp_id", "auth_seq_id", "auth_asym_id", "pdbx_PDB_model_num"
        };

        static readonly string[] Atoms =
        {
            "ATOM 1 N N . GLY A 1 1 0 0 0 aN aGLY 28 X 1",
            "ATOM 2 C CA . GLY A 1 1 1.5 0 0 aCA aGLY 28 X 1",
            "ATOM 3 N N . ALA A 1 2 9 0 0 aN aALA 29 X 1",
            "HETATM 4 FE FE . HEM B 2 . 20 0 0 aFE aHEM 508 X 1",
            "HETATM 5 O O . HOH C 3 . 40 0 0 aO aHOH 601 X 1"
        };

        /// <summary>The atoms without some columns, and with other values in some</summary>
        static string AtomSite(string[] without = null, Dictionary<string, string> values = null)
        {
            var kept = Enumerable.Range(0, Columns.Length).Where(i => without == null || !without.Contains(Columns[i])).ToArray();
            string value;
            var rows = Atoms.Select(a => a.Split(' ')).Select(a => string.Join(" ", kept.Select(i => values != null && values.TryGetValue(Columns[i], out value) ? value : a[i])));
            return "loop_\n" + string.Concat(kept.Select(i => "_atom_site." + Columns[i] + "\n")) + string.Join("\n", rows) + "\n#\n";
        }

        static StructureReaderResult Read(params string[] parts)
        {
            return StructureReader.ReadString("test.cif", "data_test\n#\n" + string.Concat(parts));
        }

        static string[] Residues(StructureReaderResult result)
        {
            return result.Structure.PdbResidues().Select(r => r.Name + " " + r.Number + " " + r.ChainIdentifier).ToArray();
        }

        [Fact]
        public void AuthorNamesAreReadWhenTheFileHasThem()
        {
            var result = Read(AtomSite());
            Assert.Equal(new[] { "aGLY 28 X", "aALA 29 X", "aHEM 508 X", "aHOH 601 X" }, Residues(result));
            Assert.Equal("aN", result.Structure.Atoms.First().PdbName());
            Assert.Equal(new[] { 1, 1, 1, 2, 3 }, result.Structure.Atoms.OrderBy(a => a.Id).Select(a => a.PdbEntityId()));
        }

        [Fact]
        public void AlphaFoldServer_NamesFromLabelNumbersAndChainsFromAuth()
        {
            // The ligand and the water have no label_seq_id
            var result = Read(AtomSite(without: new[] { "auth_atom_id", "auth_comp_id" }));
            Assert.Equal(new[] { "GLY 28 X", "ALA 29 X", "HEM 508 X", "HOH 601 X" }, Residues(result));
            Assert.Equal("N", result.Structure.Atoms.First().PdbName());
        }

        [Fact]
        public void PyMol_NumbersFromLabelAndNoEntities()
        {
            // PyMOL numbers all residues in label_seq_id
            var pymol = AtomSite(without: new[] { "auth_atom_id", "auth_comp_id", "auth_seq_id" }, values: new Dictionary<string, string> { { "label_entity_id", "?" } })
                .Replace("HEM B ? .", "HEM B ? 508").Replace("HOH C ? .", "HOH C ? 601");
            var result = Read(pymol);
            Assert.Equal(new[] { "GLY 1 X", "ALA 2 X", "HEM 508 X", "HOH 601 X" }, Residues(result));
            Assert.Equal(5, result.Structure.Atoms.Count);
            Assert.All(result.Structure.Atoms, a => Assert.Equal(1, a.PdbEntityId()));
        }

        [Fact]
        public void ChainsFromLabelWhenOtherColumnsAreMissingToo()
        {
            var result = Read(AtomSite(without: new[] { "auth_atom_id", "auth_comp_id", "auth_asym_id" }));
            Assert.Equal(new[] { "GLY 28 A", "ALA 29 A", "HEM 508 B", "HOH 601 C" }, Residues(result));
        }

        [Fact]
        public void WithoutAuthorChainsAloneTheChainStaysEmpty()
        {
            // As before: stored sessions of MOLEonline have results with these names
            var result = Read(AtomSite(without: new[] { "auth_asym_id" }));
            Assert.Equal(new[] { "aGLY 28 ", "aALA 29 ", "aHEM 508 ", "aHOH 601 " }, Residues(result));
        }

        [Theory]
        [InlineData("?")]
        [InlineData(".")]
        public void ResiduesOfUnnamedAuthorChainsStayApart(string unknown)
        {
            // GLY and ALA with the same number in two chains; PyMOL writes a blank chain like this
            var twoChains = AtomSite(without: new[] { "auth_atom_id", "auth_comp_id" }, values: new Dictionary<string, string> { { "auth_asym_id", unknown } })
                .Replace("ALA A 1 2 9 0 0 29", "ALA D 1 1 9 0 0 28");
            Assert.Equal(new[] { "GLY 28 A", "ALA 28 D", "HEM 508 B", "HOH 601 C" }.OrderBy(r => r), Residues(Read(twoChains)).OrderBy(r => r));
        }

        [Fact]
        public void ResiduesStayApartWithoutAuthorChainsAndEntities()
        {
            var twoChains = AtomSite(without: new[] { "auth_asym_id" }, values: new Dictionary<string, string> { { "label_entity_id", "?" } })
                .Replace("ALA A ? 2 9 0 0 aN aALA 29", "ALA D ? 1 9 0 0 aN aALA 28");
            Assert.Equal(new[] { "aGLY 28 A", "aALA 28 D", "aHEM 508 B", "aHOH 601 C" }.OrderBy(r => r), Residues(Read(twoChains)).OrderBy(r => r));
        }

        [Theory]
        [InlineData("GLY A 1", "GLY A ?")]
        [InlineData("HOH C 3", "HOH C ?")]
        public void OneUnknownEntityIsEnoughToReplaceAllUnknownChains(string known, string unknown)
        {
            // Before or after the atoms of the other chains
            var twoChains = AtomSite(values: new Dictionary<string, string> { { "auth_asym_id", "." } })
                .Replace("ALA A 1 2 9 0 0 aN aALA 29", "ALA D 1 1 9 0 0 aN aALA 28").Replace(known, unknown);
            Assert.Equal(new[] { "aGLY 28 A", "aALA 28 D", "aHEM 508 B", "aHOH 601 C" }.OrderBy(r => r), Residues(Read(twoChains)).OrderBy(r => r));
        }

        [Fact]
        public void AnUnknownEntityInASkippedModelCountsToo()
        {
            var firstModel = AtomSite(values: new Dictionary<string, string> { { "auth_asym_id", "." } });
            var result = Read(firstModel.Replace("\n#\n", "\nATOM 6 N N . GLY A ? 1 0 0 0 aN aGLY 28 . 2\n#\n"));
            Assert.Equal(new[] { "aGLY 28 A", "aALA 29 A", "aHEM 508 B", "aHOH 601 C" }, Residues(result));
            Assert.Equal(5, result.Structure.Atoms.Count);
        }

        [Fact]
        public void TheChainIsEmptyWhenTheLabelOneIsUnknownToo()
        {
            var result = Read(AtomSite(without: new[] { "auth_atom_id", "auth_comp_id" }, values: new Dictionary<string, string> { { "auth_asym_id", "." }, { "label_asym_id", "." } }));
            Assert.Equal(new[] { "GLY 28 ", "ALA 29 ", "HEM 508 ", "HOH 601 " }, Residues(result));
        }

        [Fact]
        public void UnknownAuthorChainsOfCompleteFilesAreReadAsBefore()
        {
            var result = Read(AtomSite(values: new Dictionary<string, string> { { "auth_asym_id", "?" } }));
            Assert.Equal(new[] { "aGLY 28 ?", "aALA 29 ?", "aHEM 508 ?", "aHOH 601 ?" }, Residues(result));
        }

        [Theory]
        [InlineData("atom")]
        [InlineData("comp")]
        [InlineData("seq")]
        public void AtomsNeedOneOfBothColumns(string column)
        {
            var error = Assert.ThrowsAny<Exception>(() => Read(AtomSite(without: new[] { "auth_" + column + "_id", "label_" + column + "_id" })));
            Assert.Contains("The field '_atom_site.auth_" + column + "_id' is required.", error.ToString());
        }

        [Fact]
        public void AnAtomWithoutANumberIsAnError()
        {
            var error = Assert.ThrowsAny<Exception>(() => Read(AtomSite(without: new[] { "auth_seq_id" })));
            Assert.Contains("The value of '_atom_site.auth_seq_id' is required.", error.ToString());
        }
    }
}
