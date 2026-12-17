using StardewGenetics.Host;

namespace StardewGenetics.Base.Tests;

public sealed class B3GeneBankViewModelTests
{
    private sealed class FakeGateway : IGeneBankOperations
    {
        internal List<HostGeneBankRequest> Requests {get;}=new();
        internal Func<HostGeneBankRequest,HostGeneBankOperationResult> Handler {get;set;}=
            _=>new HostGeneBankOperationResult(HostOperationStatus.Completed);
        public HostGeneBankOperationResult Submit(HostGeneBankRequest request)
        {
            Requests.Add(request);
            return Handler(request);
        }
    }

    private sealed class Harness
    {
        internal GeneBankViewSource Source {get;set;}
        internal GeneBankFavoritesState Favorites {get;}=new();
        internal FakeGateway Gateway {get;}=new();
        internal int FavoriteSaves;
        internal int RequestCounter;
        internal string PlayerId {get;set;}="player-1";
        internal GeneticsBrowserText Text {get;}=B2TestSupport.EnglishText();
        private GeneBankViewModel? viewModel;

        internal Harness(params GeneBankRecordView[] records)
        {
            Source=new GeneBankViewSource(HostGeneBankReadStatus.Available,null,1,1,
                records.ToArray(),Array.Empty<GeneBankInventoryItem>(),true,false,null);
        }

        internal GeneBankViewModel Vm => viewModel??=new GeneBankViewModel(()=>Source,Gateway,Favorites,PlayerId,
            ()=>FavoriteSaves++,Text,()=>"req-"+(++RequestCounter));

        internal static GeneBankRecordView Record(string id,string species="species.x",string speciesName="Parsnip",
            int quantity=5,int quality=6,bool protectedFlag=false,bool mastered=true,string? genotypeKey=null,
            int? ploidy=2,string lineage="known",int? generation=1,string trait="growth_speed",
            string phenotype="growth=strong",bool lineageAllowed=true,bool ploidyVisible=true)
        {
            int normalizedQuality=quality==6?0:quality;
            return new GeneBankRecordView
            {
                RecordId=id,
                MaterialId=id,
                ItemName=id+" Seeds",
                Quantity=quantity,
                Quality=normalizedQuality,
                QualityLabel=GeneBankPresentation.QualityLabel(normalizedQuality,English()),
                Protected=protectedFlag,
                SpeciesId=species,
                SpeciesName=speciesName,
                RoleLabel="Seed",
                Knowledge=mastered?KnowledgeLevel.Mastered:KnowledgeLevel.Observed,
                KnowledgeLabel=mastered?"Mastered":"Observed",
                VisibleTraits=new[]{new GeneBankVisibleTrait(trait,"Growth Speed",phenotype)},
                PloidyVisible=ploidyVisible,
                VisiblePloidy=ploidyVisible?ploidy:null,
                VisiblePloidyText=ploidyVisible&&ploidy.HasValue?ploidy.Value+"n":"Restricted by research difficulty",
                MasteredAllowed=mastered,
                GenotypeMasteredVisible=mastered&&genotypeKey!=null,
                VisibleGenotypeKey=mastered?genotypeKey:null,
                VisibleGenotypeText=mastered?genotypeKey??"Untested":"Restricted by research difficulty",
                VisibleAlleleText=mastered?genotypeKey??"Untested":"Restricted by research difficulty",
                LineageAllowed=lineageAllowed,
                VisibleLineageKey=lineageAllowed?lineage:"",
                VisibleLineageText=lineageAllowed?"Known":"Restricted by research difficulty",
                VisibleGeneration=lineageAllowed?generation:null,
                VisibleGenerationText=lineageAllowed&&generation.HasValue?"Generation "+generation:"Restricted by research difficulty",
                PhenotypeSignature=phenotype,
                SearchText=string.Join("\n",new[]{id+" Seeds",speciesName,"Seed","Mastered",trait,phenotype,
                    mastered?genotypeKey??"Untested":"Restricted",lineageAllowed?lineage:"",""}),
                Detail=new MaterialDetailViewModel("Genetic Details",id+" Seeds","Mastered","",
                    Array.Empty<PresentationSection>(),"Help")
            };
        }

        private static GeneticsBrowserText English()=>B2TestSupport.EnglishText();

        internal static GeneBankInventoryItem Inventory(int slot,string name,int quantity,string? materialId,
            bool canDeposit=true,int quality=0)=>new(slot,name,quantity,quality,
            GeneBankPresentation.QualityLabel(quality,English()),canDeposit,materialId,"Seed");
    }

    [Fact]
    public void FavoritesArePersonalSaveScopedStaleSafeAndAutoFavoriteFromFavoritesView()
    {
        var first=Harness.Record("r1",genotypeKey:"gen-1");
        var second=Harness.Record("r2",genotypeKey:"gen-2");
        var harness=new Harness(first,second);
        var otherPlayer=new Harness(first,second) { PlayerId="player-2" };
        var vm=harness.Vm;
        var other=otherPlayer.Vm;
        var item=vm.Entries.First(entry=>entry.RecordId=="r1");
        vm.ToggleFavorite(item);
        Assert.True(harness.Favorites.Contains("player-1","r1"));
        Assert.False(harness.Favorites.Contains("player-2","r1"));
        other.Refresh();
        Assert.False(other.Entries.First(entry=>entry.RecordId=="r1").Favorite);
        Assert.Equal(1,harness.FavoriteSaves);

        vm.SelectView(vm.Views.Single(option=>option.Mode==GeneBankViewMode.Favorites));
        Assert.Single(vm.Entries);
        Assert.Equal("r1",vm.Entries[0].RecordId);

        harness.Favorites.Toggle("player-1","ghost-record");
        vm.Refresh();
        Assert.Single(vm.Entries);
        Assert.Equal("r1",vm.Entries[0].RecordId);
        Assert.Equal(1,harness.Favorites.PruneMissing("player-1",
            new HashSet<string>(StringComparer.Ordinal){"r1","r2"}));
        Assert.False(harness.Favorites.Contains("player-1","ghost-record"));

        harness.Favorites.Toggle("player-1","r1");
        harness.Source=harness.Source with
        {
            Inventory=new[]{Harness.Inventory(0,"Parsnip Seeds",3,"mat-in")}
        };
        vm.Refresh();
        vm.SelectView(vm.Views.Single(option=>option.Mode==GeneBankViewMode.Favorites));
        Assert.Empty(vm.Entries);
        harness.Gateway.Handler=request=>
        {
            if(request.Action==HostGeneBankAction.DepositInventory&&request.SourceSlot==0)
            {
                harness.Source=harness.Source with
                {
                    CoreRevision=harness.Source.CoreRevision+1,
                    BankRevision=harness.Source.BankRevision+1,
                    Records=harness.Source.Records.Append(Harness.Record("r-new",genotypeKey:"gen-new")).ToArray(),
                    Inventory=Array.Empty<GeneBankInventoryItem>()
                };
                return new HostGeneBankOperationResult(HostOperationStatus.Completed,
                    AffectedRecordIds:new[]{"r-new"});
            }
            return new HostGeneBankOperationResult(HostOperationStatus.Rejected,"host.bank.unknown");
        };
        vm.DepositStack(vm.InventoryItems[0]);
        Assert.True(harness.Favorites.Contains("player-1","r-new"));
        Assert.Contains(vm.Entries,entry=>entry.RecordId=="r-new");
        Assert.Equal(2,harness.FavoriteSaves);
        var requestSent=Assert.Single(harness.Gateway.Requests);
        Assert.Equal(HostGeneBankAction.DepositInventory,requestSent.Action);
        Assert.Equal(0,requestSent.SourceSlot);
        Assert.Equal(3,requestSent.Quantity);
        Assert.Equal("mat-in",requestSent.ExpectedMaterialId);
        Assert.Equal(3,requestSent.ExpectedQuantity);
        Assert.False(string.IsNullOrWhiteSpace(requestSent.RequestId));
    }

    [Fact]
    public void DepositAllReportsCompletedSkippedAndRemainingThenStopsOnUnavailable()
    {
        var harness=new Harness();
        harness.Source=harness.Source with
        {
            Inventory=new[]
            {
                Harness.Inventory(0,"Good A",2,"mat-a"),
                Harness.Inventory(1,"Stone",5,null,canDeposit:false),
                Harness.Inventory(2,"Good B",4,"mat-b"),
                Harness.Inventory(3,"Good C",1,"mat-c")
            }
        };
        var calls=0;
        harness.Gateway.Handler=request=>
        {
            calls++;
            if(request.SourceSlot==0)return new HostGeneBankOperationResult(HostOperationStatus.Completed);
            if(request.SourceSlot==2)
                return new HostGeneBankOperationResult(HostOperationStatus.Unavailable,"host.save.unavailable");
            return new HostGeneBankOperationResult(HostOperationStatus.Completed);
        };
        var vm=harness.Vm;
        vm.DepositAll();
        Assert.Equal(2,calls);
        Assert.Equal(1,vm.LastBatchCompleted);
        Assert.Equal(1,vm.LastBatchSkipped);
        Assert.Equal(0,vm.LastBatchFailed);
        Assert.Equal(2,vm.LastBatchRemaining);
        Assert.True(vm.LastBatchStoppedRecovery);
        Assert.Contains(harness.Gateway.Requests,request=>request.SourceSlot==0&&request.Quantity==2);
        Assert.DoesNotContain(harness.Gateway.Requests,request=>request.SourceSlot==3);

        var invalidHarness=new Harness();
        invalidHarness.Source=invalidHarness.Source with
        {
            Inventory=new[]{Harness.Inventory(0,"Stone",5,null,canDeposit:false)}
        };
        var invalidVm=invalidHarness.Vm;
        invalidVm.DepositStack(invalidVm.InventoryItems[0]);
        Assert.Empty(invalidHarness.Gateway.Requests);
        Assert.Contains("cannot be stored",invalidVm.StatusMessage,StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void DepositRejectsSlotReplacementQuantityChangeAndBatchDrift()
    {
        var replaced=new Harness();
        replaced.Source=replaced.Source with
        {
            Inventory=new[]{Harness.Inventory(0,"Original",2,"mat-a")}
        };
        var single=replaced.Vm;
        var original=single.InventoryItems[0];
        replaced.Source=replaced.Source with
        {
            Inventory=new[]{Harness.Inventory(0,"Replacement",2,"mat-b")}
        };
        single.DepositStack(original);
        Assert.Empty(replaced.Gateway.Requests);
        Assert.Contains("source item changed",single.StatusMessage,StringComparison.OrdinalIgnoreCase);
        Assert.Equal("mat-b",single.InventoryItems[0].MaterialId);

        var resized=new Harness();
        resized.Source=resized.Source with
        {
            Inventory=new[]{Harness.Inventory(0,"Original",2,"mat-a")}
        };
        var one=resized.Vm;
        var beforeQuantity=one.InventoryItems[0];
        resized.Source=resized.Source with
        {
            Inventory=new[]{Harness.Inventory(0,"Original",3,"mat-a")}
        };
        one.DepositOne(beforeQuantity);
        Assert.Empty(resized.Gateway.Requests);
        Assert.Contains("source item changed",one.StatusMessage,StringComparison.OrdinalIgnoreCase);
        Assert.Equal(3,one.InventoryItems[0].Item.Quantity);

        var batchHarness=new Harness();
        batchHarness.Source=batchHarness.Source with
        {
            Inventory=new[]
            {
                Harness.Inventory(0,"First",2,"mat-first"),
                Harness.Inventory(1,"Second",3,"mat-second")
            }
        };
        var batch=batchHarness.Vm;
        batchHarness.Gateway.Handler=request=>
        {
            if(request.Action==HostGeneBankAction.DepositInventory&&request.SourceSlot==0)
            {
                batchHarness.Source=batchHarness.Source with
                {
                    CoreRevision=batchHarness.Source.CoreRevision+1,
                    BankRevision=batchHarness.Source.BankRevision+1,
                    Inventory=new[]{Harness.Inventory(1,"Replaced",3,"mat-replaced")}
                };
                return new HostGeneBankOperationResult(HostOperationStatus.Completed);
            }
            return new HostGeneBankOperationResult(HostOperationStatus.Rejected,"host.bank.unknown");
        };
        batch.DepositAll();
        var requestSent=Assert.Single(batchHarness.Gateway.Requests);
        Assert.Equal("mat-first",requestSent.ExpectedMaterialId);
        Assert.Equal(2,requestSent.ExpectedQuantity);
        Assert.Equal(1,batch.LastBatchCompleted);
        Assert.Equal(1,batch.LastBatchFailed);
        Assert.False(batch.LastBatchStoppedRecovery);
        Assert.Contains("source item changed",batch.StatusMessage,StringComparison.OrdinalIgnoreCase);
        Assert.Equal("mat-replaced",batch.InventoryItems[0].MaterialId);
    }

    [Fact]
    public void WithdrawProtectedRequiresBoundConfirmationAndCancelPreservesState()
    {
        var record=Harness.Record("r1",quantity:5,protectedFlag:true,genotypeKey:"gen-1");
        var harness=new Harness(record);
        var vm=harness.Vm;
        var item=vm.Entries.Single();
        harness.Gateway.Handler=request=>
        {
            if(request.ConfirmationToken==null)
                return new HostGeneBankOperationResult(HostOperationStatus.ConfirmationRequired,
                    "host.bank.confirmation_required",new[]{"r1"},
                    HostGeneBankConfirmationFlags.ProtectedRecord,"tok-prot-1",2);
            return request.ConfirmationToken=="tok-prot-1"
                ?new HostGeneBankOperationResult(HostOperationStatus.Completed,TargetSlot:2)
                :new HostGeneBankOperationResult(HostOperationStatus.Rejected,"host.bank.confirmation_stale");
        };
        vm.WithdrawStack(item);
        Assert.True(vm.HasPendingConfirmation);
        Assert.Contains("protected",vm.PendingConfirmationText,StringComparison.OrdinalIgnoreCase);
        Assert.Single(harness.Gateway.Requests);
        var firstRequest=harness.Gateway.Requests[0];
        Assert.Null(firstRequest.ConfirmationToken);
        Assert.Equal(5,firstRequest.Quantity);
        Assert.Equal(5,firstRequest.ExpectedQuantity);
        Assert.True(firstRequest.ManualOperation);
        vm.ConfirmPending();
        Assert.False(vm.HasPendingConfirmation);
        Assert.Equal(2,harness.Gateway.Requests.Count);
        var confirmed=harness.Gateway.Requests[1];
        Assert.Equal(firstRequest.RequestId,confirmed.RequestId);
        Assert.Equal("tok-prot-1",confirmed.ConfirmationToken);
        Assert.True(confirmed.ManualOperation);
        Assert.Equal(-1,confirmed.TargetSlot);
        Assert.Contains("Withdrew",vm.StatusMessage,StringComparison.OrdinalIgnoreCase);
        Assert.Contains("slot 3",vm.StatusMessage,StringComparison.OrdinalIgnoreCase);

        var cancelHarness=new Harness(Harness.Record("r2",quantity:4,protectedFlag:true));
        var cancelVm=cancelHarness.Vm;
        cancelHarness.Gateway.Handler=_=>new HostGeneBankOperationResult(
            HostOperationStatus.ConfirmationRequired,"host.bank.confirmation_required",new[]{"r2"},
            HostGeneBankConfirmationFlags.ProtectedRecord,"tok-2",1);
        cancelVm.WithdrawOne(cancelVm.Entries.Single());
        Assert.True(cancelVm.HasPendingConfirmation);
        cancelVm.CancelPending();
        Assert.False(cancelVm.HasPendingConfirmation);
        Assert.Single(cancelHarness.Gateway.Requests);
        Assert.Equal(1,cancelVm.Entries.Count);
        Assert.Equal("r2",cancelVm.Entries[0].RecordId);
        Assert.Contains("cancelled",cancelVm.StatusMessage,StringComparison.OrdinalIgnoreCase);

        var staleHarness=new Harness(Harness.Record("r3",quantity:2,protectedFlag:true));
        var staleVm=staleHarness.Vm;
        staleHarness.Gateway.Handler=request=>request.ConfirmationToken==null
            ?new HostGeneBankOperationResult(HostOperationStatus.ConfirmationRequired,
                "host.bank.confirmation_required",new[]{"r3"},HostGeneBankConfirmationFlags.ProtectedRecord,
                "tok-old",0)
            :new HostGeneBankOperationResult(HostOperationStatus.Rejected,"host.bank.confirmation_stale");
        staleVm.WithdrawOne(staleVm.Entries.Single());
        staleVm.ConfirmPending();
        Assert.False(staleVm.HasPendingConfirmation);
        Assert.Contains("no longer matches",staleVm.StatusMessage,StringComparison.OrdinalIgnoreCase);

        var quantityHarness=new Harness(Harness.Record("r4",quantity:6,genotypeKey:"gen-4"));
        var quantityVm=quantityHarness.Vm;
        quantityVm.WithdrawQuantityText="2";
        quantityHarness.Gateway.Handler=request=>new HostGeneBankOperationResult(HostOperationStatus.Completed);
        quantityVm.WithdrawQuantitySelected();
        var quantityRequest=Assert.Single(quantityHarness.Gateway.Requests);
        Assert.Equal(2,quantityRequest.Quantity);
        Assert.Equal("r4",quantityRequest.RecordId);
        quantityHarness.Gateway.Requests.Clear();
        quantityVm.WithdrawQuantityText="0";
        quantityVm.WithdrawQuantitySelected();
        Assert.Empty(quantityHarness.Gateway.Requests);
        Assert.Contains("valid quantity",quantityVm.StatusMessage,StringComparison.OrdinalIgnoreCase);
        quantityVm.WithdrawQuantityText="abc";
        quantityVm.WithdrawQuantitySelected();
        Assert.Empty(quantityHarness.Gateway.Requests);
    }

    [Fact]
    public void BatchWithdrawUsesLowQualityPrioritySkipsProtectedAndStopsOnFullBag()
    {
        var harness=new Harness(
            Harness.Record("r-gold",quantity:5,quality:2,genotypeKey:"gen-g"),
            Harness.Record("r-normal",quantity:5,quality:0,genotypeKey:"gen-n"),
            Harness.Record("r-protected",quantity:9,quality:0,protectedFlag:true,genotypeKey:"gen-p"),
            Harness.Record("r-silver",quantity:5,quality:1,genotypeKey:"gen-s"));
        var vm=harness.Vm;
        foreach(var entry in vm.Entries)vm.ToggleBatch(entry);
        Assert.Equal(4,vm.Entries.Count(entry=>entry.BatchSelected));
        harness.Gateway.Handler=request=>
        {
            if(request.RecordId=="r-normal")
            {
                harness.Source=harness.Source with
                {
                    CoreRevision=harness.Source.CoreRevision+1,
                    BankRevision=harness.Source.BankRevision+1,
                    Records=harness.Source.Records.Where(record=>record.RecordId!="r-normal").ToArray()
                };
                return new HostGeneBankOperationResult(HostOperationStatus.Completed,TargetSlot:0);
            }
            if(request.RecordId=="r-silver")
                return new HostGeneBankOperationResult(HostOperationStatus.Rejected,"host.bank.no_space");
            return new HostGeneBankOperationResult(HostOperationStatus.Completed,TargetSlot:1);
        };
        vm.WithdrawBatchSelected();
        Assert.Equal(2,harness.Gateway.Requests.Count);
        Assert.Equal("r-normal",harness.Gateway.Requests[0].RecordId);
        Assert.Equal("r-silver",harness.Gateway.Requests[1].RecordId);
        Assert.All(harness.Gateway.Requests,request=>Assert.Equal(5,request.Quantity));
        Assert.All(harness.Gateway.Requests,request=>Assert.False(request.ManualOperation));
        Assert.DoesNotContain(harness.Gateway.Requests,request=>request.RecordId=="r-protected");
        Assert.DoesNotContain(harness.Gateway.Requests,request=>request.RecordId=="r-gold");
        Assert.Equal(1,vm.LastBatchCompleted);
        Assert.Equal(1,vm.LastBatchProtectedSkipped);
        Assert.Equal(2,vm.LastBatchRemaining);
        Assert.True(vm.LastBatchSpaceFull);
        Assert.Contains("Stopped",vm.StatusMessage,StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(vm.Entries,entry=>entry.RecordId=="r-normal");
        Assert.Contains(vm.Entries,entry=>entry.RecordId=="r-gold");
        Assert.Contains(vm.Entries,entry=>entry.RecordId=="r-silver");
    }

    [Fact]
    public void BatchWithdrawMixedConfirmationCancelKeepsCompletedAndRemainingConsistent()
    {
        var harness=new Harness(
            Harness.Record("r1",quantity:3,genotypeKey:"gen-1"),
            Harness.Record("r2",quantity:4,genotypeKey:"gen-2"));
        var vm=harness.Vm;
        foreach(var entry in vm.Entries)vm.ToggleBatch(entry);
        harness.Gateway.Handler=request=>
        {
            if(request.RecordId=="r1"&&request.ConfirmationToken==null)
                return new HostGeneBankOperationResult(HostOperationStatus.ConfirmationRequired,
                    "host.bank.confirmation_required",new[]{"r1"},HostGeneBankConfirmationFlags.MixedLineage,
                    "tok-mixed",0);
            return new HostGeneBankOperationResult(HostOperationStatus.Rejected,"host.bank.stale");
        };
        vm.WithdrawBatchSelected();
        Assert.True(vm.HasPendingConfirmation);
        Assert.Contains("irreversibly lost",vm.PendingConfirmationText,StringComparison.OrdinalIgnoreCase);
        vm.CancelPending();
        Assert.False(vm.HasPendingConfirmation);
        Assert.Single(harness.Gateway.Requests);
        Assert.Equal(0,vm.LastBatchCompleted);
        Assert.Equal(2,vm.LastBatchRemaining);
        Assert.True(vm.LastBatchCancelledMixed);
        Assert.Equal(2,vm.Entries.Count);
        Assert.Contains("Declined",vm.StatusMessage,StringComparison.OrdinalIgnoreCase);

        var confirmHarness=new Harness(
            Harness.Record("r1",quantity:3,genotypeKey:"gen-1"),
            Harness.Record("r2",quantity:4,genotypeKey:"gen-2"));
        var confirmVm=confirmHarness.Vm;
        foreach(var entry in confirmVm.Entries)confirmVm.ToggleBatch(entry);
        confirmHarness.Gateway.Handler=request=>
        {
            if(request.RecordId=="r1"&&request.ConfirmationToken==null)
                return new HostGeneBankOperationResult(HostOperationStatus.ConfirmationRequired,
                    "host.bank.confirmation_required",new[]{"r1"},HostGeneBankConfirmationFlags.MixedLineage,
                    "tok-mixed",0);
            if(request.RecordId=="r1"&&request.ConfirmationToken=="tok-mixed")
            {
                confirmHarness.Source=confirmHarness.Source with
                {
                    CoreRevision=confirmHarness.Source.CoreRevision+1,
                    BankRevision=confirmHarness.Source.BankRevision+1,
                    Records=confirmHarness.Source.Records.Where(record=>record.RecordId!="r1").ToArray()
                };
                return new HostGeneBankOperationResult(HostOperationStatus.Completed,TargetSlot:0);
            }
            if(request.RecordId=="r2")
            {
                confirmHarness.Source=confirmHarness.Source with
                {
                    CoreRevision=confirmHarness.Source.CoreRevision+1,
                    BankRevision=confirmHarness.Source.BankRevision+1,
                    Records=confirmHarness.Source.Records.Where(record=>record.RecordId!="r2").ToArray()
                };
                return new HostGeneBankOperationResult(HostOperationStatus.Completed,TargetSlot:1);
            }
            return new HostGeneBankOperationResult(HostOperationStatus.Rejected,"host.bank.stale");
        };
        confirmVm.WithdrawBatchSelected();
        Assert.True(confirmVm.HasPendingConfirmation);
        confirmVm.ConfirmPending();
        Assert.False(confirmVm.HasPendingConfirmation);
        Assert.Equal(2,confirmVm.LastBatchCompleted);
        Assert.Equal(0,confirmVm.LastBatchRemaining);
        Assert.Equal(3,confirmHarness.Gateway.Requests.Count);
        Assert.Equal("tok-mixed",confirmHarness.Gateway.Requests[1].ConfirmationToken);
        Assert.Equal("r2",confirmHarness.Gateway.Requests[2].RecordId);
        Assert.Empty(confirmVm.Entries);
    }

    [Fact]
    public void OneClickMergeSkipsProtectedAndIncompatibleAndConfirmsMixedMerges()
    {
        var harness=new Harness(
            Harness.Record("r1",quantity:2,genotypeKey:"gen-1"),
            Harness.Record("r2",quantity:3,genotypeKey:"gen-1"),
            Harness.Record("r3",quantity:4,protectedFlag:true,genotypeKey:"gen-1"),
            Harness.Record("r4",quantity:5,genotypeKey:"gen-1"));
        var vm=harness.Vm;
        int merges=0;
        harness.Gateway.Handler=request=>
        {
            if(request.Action!=HostGeneBankAction.MergeRecords)
                return new HostGeneBankOperationResult(HostOperationStatus.Rejected,"host.bank.unknown");
            if(request.RecordId=="r1"&&request.TargetRecordId=="r2")
            {
                harness.Source=harness.Source with
                {
                    CoreRevision=harness.Source.CoreRevision+1,
                    BankRevision=harness.Source.BankRevision+1,
                    Records=harness.Source.Records.Where(record=>record.RecordId is not ("r1" or "r2"))
                        .Append(Harness.Record("merged-1",quantity:5,genotypeKey:"gen-1")).ToArray()
                };
                merges++;
                return new HostGeneBankOperationResult(HostOperationStatus.Completed,
                    AffectedRecordIds:new[]{"merged-1"});
            }
            if(request.RecordId=="merged-1"&&request.TargetRecordId=="r4"&&request.ConfirmationToken==null)
                return new HostGeneBankOperationResult(HostOperationStatus.ConfirmationRequired,
                    "host.bank.confirmation_required",new[]{"merged-1"},
                    HostGeneBankConfirmationFlags.MixedLineage,"tok-merge",-1);
            if(request.RecordId=="merged-1"&&request.TargetRecordId=="r4"&&request.ConfirmationToken=="tok-merge")
            {
                harness.Source=harness.Source with
                {
                    CoreRevision=harness.Source.CoreRevision+1,
                    BankRevision=harness.Source.BankRevision+1,
                    Records=harness.Source.Records.Where(record=>record.RecordId is not ("merged-1" or "r4"))
                        .Append(Harness.Record("merged-2",quantity:10,genotypeKey:"gen-1")).ToArray()
                };
                merges++;
                return new HostGeneBankOperationResult(HostOperationStatus.Completed,
                    AffectedRecordIds:new[]{"merged-2"});
            }
            return new HostGeneBankOperationResult(HostOperationStatus.Rejected,
                "host.bank.merge_incompatible");
        };
        vm.MergeOneClick();
        Assert.True(vm.HasPendingConfirmation);
        Assert.Contains("irreversibly lost",vm.PendingConfirmationText,StringComparison.OrdinalIgnoreCase);
        vm.ConfirmPending();
        Assert.False(vm.HasPendingConfirmation);
        Assert.Equal(2,merges);
        Assert.Equal(2,vm.LastBatchCompleted);
        Assert.Equal(1,vm.LastBatchProtectedSkipped);
        Assert.Equal(3,harness.Gateway.Requests.Count);
        Assert.Contains(harness.Gateway.Requests,request=>request.ConfirmationToken=="tok-merge");
        Assert.DoesNotContain(harness.Gateway.Requests,request=>request.RecordId=="r3"||request.TargetRecordId=="r3");
        Assert.All(harness.Gateway.Requests,request=>Assert.False(request.ManualOperation));

        var cancelHarness=new Harness(
            Harness.Record("r1",quantity:2,genotypeKey:"gen-1"),
            Harness.Record("r2",quantity:3,genotypeKey:"gen-1"),
            Harness.Record("r3",quantity:4,protectedFlag:true,genotypeKey:"gen-1"),
            Harness.Record("r4",quantity:5,genotypeKey:"gen-1"));
        var cancelVm=cancelHarness.Vm;
        cancelHarness.Gateway.Handler=request=>
        {
            if(request.RecordId=="r1"&&request.TargetRecordId=="r2")
            {
                cancelHarness.Source=cancelHarness.Source with
                {
                    CoreRevision=cancelHarness.Source.CoreRevision+1,
                    BankRevision=cancelHarness.Source.BankRevision+1,
                    Records=cancelHarness.Source.Records.Where(record=>record.RecordId is not ("r1" or "r2"))
                        .Append(Harness.Record("merged-1",quantity:5,genotypeKey:"gen-1")).ToArray()
                };
                return new HostGeneBankOperationResult(HostOperationStatus.Completed,
                    AffectedRecordIds:new[]{"merged-1"});
            }
            if(request.RecordId=="merged-1"&&request.TargetRecordId=="r4")
                return new HostGeneBankOperationResult(HostOperationStatus.ConfirmationRequired,
                    "host.bank.confirmation_required",new[]{"merged-1"},
                    HostGeneBankConfirmationFlags.MixedLineage,"tok-cancel",-1);
            return new HostGeneBankOperationResult(HostOperationStatus.Rejected,"host.bank.merge_incompatible");
        };
        cancelVm.MergeOneClick();
        Assert.True(cancelVm.HasPendingConfirmation);
        cancelVm.CancelPending();
        Assert.Equal(1,cancelVm.LastBatchCompleted);
        Assert.Equal(0,cancelVm.LastMergeIncompatible);
        Assert.True(cancelVm.LastMergeCancelledMixed);
        Assert.Equal(2,cancelVm.LastBatchRemaining);
        Assert.Equal(2,cancelHarness.Gateway.Requests.Count);
        Assert.Contains(cancelVm.Entries,entry=>entry.RecordId=="merged-1");
        Assert.Contains(cancelVm.Entries,entry=>entry.RecordId=="r4");
        Assert.Contains(cancelVm.Entries,entry=>entry.RecordId=="r3");

        var incompatibleHarness=new Harness(
            Harness.Record("r1",quantity:2,genotypeKey:"gen-1"),
            Harness.Record("r2",quantity:3,genotypeKey:"gen-1"));
        var incompatibleVm=incompatibleHarness.Vm;
        incompatibleHarness.Gateway.Handler=_=>new HostGeneBankOperationResult(
            HostOperationStatus.Rejected,"host.bank.merge_incompatible");
        incompatibleVm.MergeOneClick();
        Assert.Single(incompatibleHarness.Gateway.Requests);
        Assert.Equal(0,incompatibleVm.LastMergeCompleted);
        Assert.Equal(1,incompatibleVm.LastMergeIncompatible);
        Assert.Equal(2,incompatibleVm.LastBatchRemaining);
    }

    [Fact]
    public void ProtectionToggleSharedStateAndGuestReadOnlyPermissions()
    {
        var harness=new Harness(Harness.Record("r1",quantity:5,genotypeKey:"gen-1"));
        var vm=harness.Vm;
        harness.Gateway.Handler=request=>
        {
            if(request.Action==HostGeneBankAction.SetProtection&&request.ProtectionValue==true)
            {
                harness.Source=harness.Source with
                {
                    CoreRevision=harness.Source.CoreRevision+1,
                    BankRevision=harness.Source.BankRevision+1,
                    Records=new[]{Harness.Record("r1",quantity:5,protectedFlag:true,genotypeKey:"gen-1")}
                };
                return new HostGeneBankOperationResult(HostOperationStatus.Completed);
            }
            return new HostGeneBankOperationResult(HostOperationStatus.Rejected,"host.bank.unknown");
        };
        vm.ToggleProtection(vm.Entries.Single());
        var protectRequest=Assert.Single(harness.Gateway.Requests);
        Assert.Equal(HostGeneBankAction.SetProtection,protectRequest.Action);
        Assert.Equal("r1",protectRequest.RecordId);
        Assert.Equal(5,protectRequest.ExpectedQuantity);
        Assert.True(protectRequest.ProtectionValue);
        Assert.True(vm.Entries.Single().Protected);
        Assert.Contains("protection is now",vm.StatusMessage,StringComparison.OrdinalIgnoreCase);

        var guestHarness=new Harness(Harness.Record("g1",quantity:4,genotypeKey:"gen-1"));
        guestHarness.Source=guestHarness.Source with
        {
            CanWrite=false,
            IsGuestReadOnly=true,
            Inventory=new[]{Harness.Inventory(0,"Seed",2,"mat-g",canDeposit:true)}
        };
        var guest=guestHarness.Vm;
        Assert.False(guest.CanWrite);
        Assert.True(guest.IsReadOnly);
        Assert.True(guest.IsGuestReadOnly);
        Assert.Contains("host",guest.ReadOnlyReason,StringComparison.OrdinalIgnoreCase);
        guest.DepositStack(guest.InventoryItems[0]);
        guest.WithdrawStack(guest.Entries.Single());
        guest.ToggleProtection(guest.Entries.Single());
        guest.MergeOneClick();
        guest.WithdrawBatchSelected();
        guest.ToggleBatch(guest.Entries.Single());
        guest.WithdrawBatchSelected();
        Assert.Empty(guestHarness.Gateway.Requests);
        Assert.Contains("host",guest.StatusMessage,StringComparison.OrdinalIgnoreCase);
        guest.ToggleFavorite(guest.Entries.Single());
        Assert.True(guestHarness.Favorites.Contains(guestHarness.PlayerId,"g1"));
    }

    [Fact]
    public void OneClickMergeGroupsRecordsAndEnforcesAttemptCapAndHostProtectedRejection()
    {
        var singletonRecords=Enumerable.Range(0,600).Select(index=>Harness.Record("single-"+index,
            genotypeKey:"gen-"+index,phenotype:"phenotype-"+index)).ToArray();
        var singletonHarness=new Harness(singletonRecords);
        var singletonVm=singletonHarness.Vm;
        singletonVm.SelectGroupMode(singletonVm.GroupModes.Single(option=>
            option.Mode==GeneBankGroupMode.VisiblePhenotype));
        singletonVm.MergeOneClick();
        Assert.Empty(singletonHarness.Gateway.Requests);
        Assert.Equal(0,singletonVm.LastMergeCompleted);
        Assert.Equal(0,singletonVm.LastMergeIncompatible);

        var manyGroups=new List<GeneBankRecordView>();
        for(int group=0;group<300;group++)
        {
            manyGroups.Add(Harness.Record("g"+group+"-a",genotypeKey:"gen-"+group,
                phenotype:"shared-"+group));
            manyGroups.Add(Harness.Record("g"+group+"-b",genotypeKey:"gen-"+group,
                phenotype:"shared-"+group));
        }
        var cappedHarness=new Harness(manyGroups.ToArray());
        cappedHarness.Gateway.Handler=_=>new HostGeneBankOperationResult(
            HostOperationStatus.Rejected,"host.bank.merge_incompatible");
        var cappedVm=cappedHarness.Vm;
        cappedVm.SelectGroupMode(cappedVm.GroupModes.Single(option=>
            option.Mode==GeneBankGroupMode.VisiblePhenotype));
        cappedVm.MergeOneClick();
        Assert.Equal(256,cappedHarness.Gateway.Requests.Count);
        Assert.Equal(256,cappedVm.LastMergeIncompatible);
        Assert.Equal(0,cappedVm.LastMergeCompleted);
        Assert.Contains("safe operation limit",cappedVm.StatusMessage,StringComparison.OrdinalIgnoreCase);
        Assert.All(cappedHarness.Gateway.Requests,request=>
        {
            string sourceId=request.RecordId!;
            string targetId=request.TargetRecordId!;
            Assert.Equal(sourceId[..sourceId.IndexOf('-')],targetId[..targetId.IndexOf('-')]);
        });

        var hostProtected=new Harness(
            Harness.Record("p-a",genotypeKey:"gen-p",phenotype:"same"),
            Harness.Record("p-b",genotypeKey:"gen-p",phenotype:"same"));
        hostProtected.Gateway.Handler=_=>new HostGeneBankOperationResult(
            HostOperationStatus.Rejected,"host.bank.protected_merge_forbidden");
        var hostProtectedVm=hostProtected.Vm;
        hostProtectedVm.SelectGroupMode(hostProtectedVm.GroupModes.Single(option=>
            option.Mode==GeneBankGroupMode.VisiblePhenotype));
        hostProtectedVm.MergeOneClick();
        Assert.Single(hostProtected.Gateway.Requests);
        Assert.Equal(1,hostProtectedVm.LastMergeSkippedProtected);
        Assert.Equal(0,hostProtectedVm.LastBatchFailed);
        Assert.Equal(0,hostProtectedVm.LastMergeCompleted);
        Assert.Contains("Protected",hostProtectedVm.StatusMessage,StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void PendingConfirmationBlocksOtherOperationsUntilResolved()
    {
        var harness=new Harness(Harness.Record("r1",quantity:5,protectedFlag:true,genotypeKey:"gen-1"));
        var vm=harness.Vm;
        harness.Gateway.Handler=request=>request.ConfirmationToken==null
            ?new HostGeneBankOperationResult(HostOperationStatus.ConfirmationRequired,
                "host.bank.confirmation_required",new[]{"r1"},HostGeneBankConfirmationFlags.ProtectedRecord,
                "tok",0)
            :new HostGeneBankOperationResult(HostOperationStatus.Completed,TargetSlot:0);
        vm.WithdrawOne(vm.Entries.Single());
        Assert.True(vm.HasPendingConfirmation);
        int before=harness.Gateway.Requests.Count;
        vm.DepositAll();
        vm.MergeOneClick();
        Assert.Equal(before,harness.Gateway.Requests.Count);
        Assert.Contains("pending confirmation",vm.StatusMessage,StringComparison.OrdinalIgnoreCase);
        vm.CancelPending();
        Assert.False(vm.HasPendingConfirmation);
    }

    [Fact]
    public void FiltersSearchGroupingComparisonAndPagingWorkOnLargeVisibleInventory()
    {
        var records=new List<GeneBankRecordView>();
        for(int i=0;i<233;i++)
        {
            string species=i%2==0?"species.a":"species.b";
            records.Add(Harness.Record("r-"+i.ToString("D3"),species,
                species=="species.a"?"Alpha":"Beta",i%7+1,i%3==0?2:0,i%11==0,i%5!=0,
                i%5!=0?"gen-"+(i%4):null,i%2==0?2:4,i%3==0?"mixed":"known",i%4,
                i%2==0?"growth_speed":"flower_color",i%2==0?"growth=strong":"color=red"));
        }
        var harness=new Harness(records.ToArray());
        harness.Source=harness.Source with
        {
            Inventory=new[]{Harness.Inventory(0,"Seed",1,"mat-0")}
        };
        var vm=harness.Vm;
        Assert.True(vm.TotalEntries==233);
        Assert.True(vm.TotalPages==24);
        Assert.Equal(10,vm.Entries.Count);
        Assert.Contains("Page 1/24",vm.PageInfo,StringComparison.Ordinal);
        vm.NextPage();
        Assert.Contains("Page 2/24",vm.PageInfo,StringComparison.Ordinal);
        for(int i=0;i<40;i++)vm.NextPage();
        Assert.Equal(24,vm.CurrentPage);
        vm.PreviousPage();
        Assert.Equal(23,vm.CurrentPage);

        vm.SelectView(vm.Views.Single(option=>option.Mode==GeneBankViewMode.Protected));
        Assert.All(vm.Entries,entry=>Assert.True(entry.Protected));
        Assert.True(vm.TotalEntries<233&&vm.TotalEntries>0);
        vm.SelectView(vm.Views.Single(option=>option.Mode==GeneBankViewMode.Favorites));
        Assert.True(vm.IsEmpty);
        vm.SelectView(vm.Views.Single(option=>option.Mode==GeneBankViewMode.All));

        vm.SelectSpecies(vm.SpeciesFilters.Single(option=>option.Key=="species.a"));
        Assert.All(vm.Entries,entry=>Assert.Equal("species.a",entry.View.SpeciesId));
        Assert.All(vm.Entries,entry=>Assert.Equal("species.a",entry.View.SpeciesId));
        vm.SelectSpecies(vm.SpeciesFilters.Single(option=>option.Key==null));
        vm.SelectQuality(vm.QualityFilters.Single(option=>option.Key=="2"));
        Assert.All(vm.Entries,entry=>Assert.Equal(2,entry.View.Quality));
        vm.SelectQuality(vm.QualityFilters.Single(option=>option.Key==null));
        Assert.True(vm.HasPloidyFilter);
        vm.SelectPloidy(vm.PloidyFilters.Single(option=>option.Key=="4"));
        Assert.All(vm.Entries,entry=>Assert.Equal(4,entry.View.VisiblePloidy));
        vm.SelectPloidy(vm.PloidyFilters[0]);
        vm.SelectTrait(vm.TraitFilters.Single(option=>option.Key=="growth_speed"));
        Assert.All(vm.Entries,entry=>Assert.Contains(entry.View.VisibleTraits,trait=>trait.EffectId=="growth_speed"));
        vm.SelectTrait(vm.TraitFilters[0]);
        vm.SelectLineage(vm.LineageFilters.Single(option=>option.Key=="mixed"));
        Assert.All(vm.Entries,entry=>Assert.Equal("mixed",entry.View.VisibleLineageKey));
        vm.SelectLineage(vm.LineageFilters[0]);
        vm.SelectGeneration(vm.GenerationFilters.Single(option=>option.Key=="2"));
        Assert.All(vm.Entries,entry=>Assert.Equal(2,entry.View.VisibleGeneration));
        vm.SelectGeneration(vm.GenerationFilters[0]);

        vm.SelectGroupMode(vm.GroupModes.Single(option=>option.Mode==GeneBankGroupMode.MasteredGenotype));
        Assert.True(vm.HasGroupFilter);
        Assert.True(vm.GroupFilters.Count>=3);
        var groupOption=vm.GroupFilters[1];
        vm.SelectGroup(groupOption);
        Assert.All(vm.Entries,entry=>
            Assert.Equal(groupOption.Key,GeneBankGrouping.GroupKey(entry.View,GeneBankGroupMode.MasteredGenotype)));
        vm.SelectGroup(vm.GroupFilters[0]);
        vm.SelectGroupMode(vm.GroupModes[0]);

        vm.SearchText="no-such-visible-value-xyz";
        Assert.True(vm.IsEmpty);
        Assert.Contains("No records",vm.EmptyMessage,StringComparison.OrdinalIgnoreCase);
        vm.SearchText="";
        vm.ClearFilters();
        Assert.True(vm.TotalEntries==233);
        vm.SelectSort(vm.SortModes.Single(option=>option.Mode==GeneBankSortMode.Quality));
        Assert.All(vm.Entries,entry=>Assert.Equal(0,entry.View.Quality));

        foreach(var entry in vm.Entries)
        {
            vm.ToggleBatch(entry);
            vm.ToggleCompare(entry);
        }
        Assert.Equal(4,vm.Entries.Count(entry=>entry.CompareSelected));
        Assert.True(vm.HasComparison);
        Assert.NotEmpty(vm.ComparisonRows);
        Assert.Contains("four",vm.StatusMessage,StringComparison.OrdinalIgnoreCase);
        vm.ClearComparison();
        Assert.False(vm.HasComparison);
        Assert.Empty(vm.ComparisonRows);
    }
}

