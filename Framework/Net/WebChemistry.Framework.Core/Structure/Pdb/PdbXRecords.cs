namespace WebChemistry.Framework.Core.Pdb
{
    using System;
    using System.Collections.Generic;
    using System.Linq;

    internal partial class PdbReader
    {
        #region Helpers
        abstract class RecordInfo
        {
            public Action OnLoop { get; set; }
            public abstract void OnSingleBase(FieldsBase f);
            public Type FieldsType { get; set; }

            public RecordInfo()
            {
                OnLoop = () => { };
            }
        }

        class RecordInfo<T> : RecordInfo
            where T : FieldsBase, new()
        {
            public Action<T> OnSingle { get; set; }

            public override void OnSingleBase(FieldsBase fs)
            {
                OnSingle((T)fs);
            }

            public RecordInfo()
            {
                FieldsType = typeof(T);
                OnSingle = _ => { };
            }
        }
        #endregion

        enum RecordType
        {
            Unknown,
            AtomSite,
            AtomComp,
            BondComp,
            Helices,
            Sheets,
            Revisions,
            Authors,
            Reflns, // Resolution
            Refine, 
            Keywords,
            Organism, // Details about the source or host organism
            ExpMethod, // Method of experiment xray, nmr, ...
            PolymerType, // polymer Type Protein, DNA, RNA, ...
            EntityType, // type of molecule natural, synthesized, GMO + EC and mol. weight,
            ModifiedResidues
        }
        
        void InitRecordsInfo()
        {
            RecordTypes = new Dictionary<string,RecordType>(StringComparer.Ordinal)
            {
                { "_atom_site",          RecordType.AtomSite    },
                { "_chem_comp_atom",     RecordType.AtomComp    },
                { "_chem_comp_bond",     RecordType.BondComp    },
                { "_struct_conf",        RecordType.Helices     },
                { "_struct_sheet_range", RecordType.Sheets      },
                { "_database_PDB_rev",   RecordType.Revisions   },
                { "_audit_author",       RecordType.Authors     },
                { "_reflns",             RecordType.Reflns      },
                { "_refine",             RecordType.Refine      },
                { "_struct_keywords",    RecordType.Keywords    },
                { "_exptl",              RecordType.ExpMethod   },
                { "_entity_src_gen",     RecordType.Organism    },
                { "_entity_src_nat",     RecordType.Organism    },
                { "_entity_poly",        RecordType.PolymerType },
                { "_entity",             RecordType.EntityType  },
                { "_pdbx_struct_mod_residue", RecordType.ModifiedResidues  }
            };

            RecordsInfo = new Dictionary<RecordType, RecordInfo>
            {
                // DEFAULT / EMPTY
                { 
                    RecordType.Unknown, 
                    new RecordInfo<NullFields>
                    {
                        OnLoop = ReadLoopElementsNoOp,
                        OnSingle = nf => { ;}
                    }
                },

                // ATOM SITE
                { 
                    RecordType.AtomSite, 
                    new RecordInfo<AtomSiteFields>  
                    {
                        OnLoop = () => { HasAtomSite = true; ReadAtomSites(); },
                        OnSingle = fields => { HasAtomSite = true; Atoms.Add(fields.GetElement().Atom); },
                    }
                },
                // COMP ATOM SITE
                { 
                    RecordType.AtomComp, 
                    new RecordInfo<CompAtomFields>  
                    {
                        OnLoop = () => { IsComp = true; ReadLoopElements<object, CompAtomFields>(null, (_, f) => CompAtomLoop(f)); },
                        OnSingle = fields => { IsComp = true; CompAtomLoop(fields); }
                    }
                },
                // COMP BOND
                { 
                    RecordType.BondComp, 
                    new RecordInfo<CompBondFields>  
                    {
                        OnLoop = () => ReadLoopElements<List<CompBondElement>, CompBondFields>(CompBonds, CollectionLoop<CompBondElement, CompBondFields>),
                        OnSingle = fields => CompBonds.Add(fields.GetElement())
                    }
                },
                // HELICES
                { 
                    RecordType.Helices, 
                    new RecordInfo<HelixFields>  
                    {
                        OnLoop = () => ReadLoopElements<List<SecondaryElementInfo>, HelixFields>(SecondaryElements, CollectionLoop<SecondaryElementInfo, HelixFields>),
                        OnSingle = fields => SecondaryElements.Add(fields.GetElement())
                    }
                },
                // SHEETS
                { 
                    RecordType.Sheets, 
                    new RecordInfo<SheetFields>
                    {
                        OnLoop = () => ReadLoopElements<List<SecondaryElementInfo>, SheetFields>(SecondaryElements, CollectionLoop<SecondaryElementInfo, SheetFields>),
                        OnSingle = fields => SecondaryElements.Add(fields.GetElement())
                    }
                },
                // AUTHORS
                { 
                    RecordType.Authors, 
                    new RecordInfo<AuthorFields>  
                    {
                        OnLoop = () => Metadata.Authors = ReadLoopElementsToList<string, AuthorFields>().ToArray(),
                        OnSingle = fields => Metadata.Authors = new[] { fields.GetElement() }
                    }
                },
                // REVISIONS
                { 
                    RecordType.Revisions, 
                    new RecordInfo<RevisionsFields>  
                    {
                        OnLoop = () => 
                        {
                            var revisions = ReadLoopElementsToList<RevisionElement, RevisionsFields>();
                            if (revisions.Count > 0)
                            {
                                Metadata.Released = revisions[0].Date;
                                Metadata.LatestRevision = revisions.Last().Date;
                            } 
                        },
                        OnSingle = fields => 
                        {
                            var rev = fields.GetElement();
                            Metadata.Released = rev.Date;
                            Metadata.LatestRevision = rev.Date;
                        }
                    }
                },
                // REFLNS
                { 
                    RecordType.Reflns, 
                    new RecordInfo<ReflnsFields>  
                    {
                        OnSingle = fields => { } // Metadata.Resolution = fields.GetElement().ResolutionHigh
                    }
                },
                // REFINE
                { 
                    RecordType.Refine, 
                    new RecordInfo<RefineFields>  
                    {
                        OnSingle = fields => Metadata.Resolution = fields.GetElement().ResolutionHigh
                    }
                },
                // KEYWORDS
                { 
                    RecordType.Keywords, 
                    new RecordInfo<KeywordsFields>  
                    {
                        OnSingle = fields => 
                        {
                            var keywords = fields.GetElement();
                            if (string.IsNullOrEmpty(keywords.PdbXKeywords))
                            {
                                Metadata.Keywords = keywords.Text.Split(",".ToCharArray(), StringSplitOptions.RemoveEmptyEntries).Select(f => f.Trim()).ToArray();
                            }
                            else
                            {
                                Metadata.Keywords = (keywords.Text + "," + keywords.PdbXKeywords)
                                    .Split(",".ToCharArray(), StringSplitOptions.RemoveEmptyEntries)
                                    .Select(f => f.Trim())
                                    .Distinct(StringComparer.Ordinal)
                                    .ToArray();
                            }
                        }
                    }
                },
                //EXPERIMENT METHOD
                {
                    RecordType.ExpMethod,
                    new RecordInfo<ExpMethodFields>
                    {
                        OnSingle = fields => Metadata.ExperimentMethod = fields.GetElement()
                    }                
                },
                //ENTITY TYPE
                {
                    RecordType.EntityType,
                    new RecordInfo<EntityTypeFields>
                    {
                        OnSingle = fields => 
                        {
                            var element = fields.GetElement();
                            Metadata.EntityDataById[element.EntityId] = element;
                        },
                        OnLoop = () => 
                        {
                            foreach (var e in ReadLoopElementsToList<PdbEntityData, EntityTypeFields>()) Metadata.EntityDataById[e.EntityId] = e;
                        }
                    }
                },
                //ORGANISM IDENTIFICATION
                {
                    RecordType.Organism,
                    new RecordInfo<OrganismFields>
                    {
                        OnSingle = fields => 
                        {
                            var element = fields.GetElement();
                            Metadata.OrganismDataByEntityId[element.EntityId] = element;
                        },
                        OnLoop = () => 
                        {
                            foreach (var e in ReadLoopElementsToList<PdbOrganismData, OrganismFields>()) Metadata.OrganismDataByEntityId[e.EntityId] = e;
                        }
                    }
                },
                //POLYMER TYPE
                {
                    RecordType.PolymerType,
                    new RecordInfo<PolymerTypeFields>
                    {
                        OnSingle = fields => 
                        {
                            var element = fields.GetElement();
                            Metadata.PolymerTypeDataByEntityId[element.EntityId] = element;
                        },
                        OnLoop = () => 
                        {
                            foreach (var e in ReadLoopElementsToList<PdbPolymerTypeData, PolymerTypeFields>()) Metadata.PolymerTypeDataByEntityId[e.EntityId] = e;
                        }
                    }
                },
                //MODRES
                {
                    RecordType.ModifiedResidues,
                    new RecordInfo<ModifiedResiduesFields>
                    {
                        OnSingle = fields => 
                        {
                            var element = fields.GetElement();
                            if (!string.IsNullOrWhiteSpace(element.ModifiedFrom)) ModifiedResidues.Add(element);
                        },
                        OnLoop = () => 
                        {
                            ModifiedResidues.AddRange(ReadLoopElementsToList<ModifiedResidueInfo, ModifiedResiduesFields>().Where(e => !string.IsNullOrWhiteSpace(e.ModifiedFrom)));
                        }
                    }
                },
            };
        }

        /// <summary>
        /// The auth_ columns are optional in mmCIF: AlphaFold Server and PyMOL leave some out. Their label_ columns are
        /// then read instead, each on its own (ligands have no label_seq_id). All other files are read as they always were.
        /// </summary>
        /// <returns>Whether a required column was missing. The chain is not one, see AtomSiteFields.</returns>
        bool ReplaceMissingAuthColumns()
        {
            if (!UseAuthTags) return false;

            var missing = new[] { "atom_id", "comp_id", "seq_id" }.Where(c => !LoopRecordMap.ContainsKey("_atom_site.auth_" + c)).ToArray();
            foreach (var column in missing)
            {
                int index;
                if (LoopRecordMap.TryGetValue("_atom_site.label_" + column, out index)) LoopRecordMap["_atom_site.auth_" + column] = index;
            }
            return missing.Length > 0;
        }

        void ReadAtomSites()
        {
            var replaced = ReplaceMissingAuthColumns();
            var fields = FieldsBase.CreateLoop<AtomSiteFields>(this);
            fields.ReplaceUnknownChains = replaced;
            var unknownChains = new List<AtomSiteElement>();
            var modelNumbers = new HashSet<string>(StringComparer.Ordinal);

            // Start at the first value line
            SyncPastLoopTags();

            while (true)
            {
                if (!AdvancePastBlanksAndComments()) return;

                if (AtLoopBoundary())
                    break; // leave boundary unconsumed

                if (!TokenizeLoopElementOrFail())
                    break;

                var site = fields.GetElement();

                // The first atom without an entity can come after others without a chain
                if (fields.ReplaceUnknownChains && unknownChains.Count > 0)
                {
                    foreach (var s in unknownChains) s.Atom.ChainIdentifier = s.LabelChain;
                    unknownChains.Clear();
                }

                var wasNew = modelNumbers.Add(site.ModelNumber);

                // Warn exactly once when we first see a second model
                if (wasNew && modelNumbers.Count == 2)
                {
                    if (!Parameters.LoadFirstModelOnly)
                        throw new NotSupportedException("Reading all models is not supported for PDBx/mmCIF files with more than one model.");
                    Warnings.Add(new OnlyFirstModelLoadedReaderWarning(CurrentLine));
                }

                if (modelNumbers.Count == 1)
                {
                    if (HandleDuplicates(site.Atom))
                    {
                        Atoms.Add(site.Atom);
                        if (!fields.ReplaceUnknownChains && site.LabelChain != null) unknownChains.Add(site);
                    }
                }

                if (!NextLine()) return;
            }
        }


        void CompAtomLoop(CompAtomFields fields)
        {
            var atom = fields.GetElement();
            /*if (HandleDuplicates(atom))*/ CompAtoms.Add(atom);
        }   
    }
}
