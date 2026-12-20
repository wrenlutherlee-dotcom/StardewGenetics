<frame layout="96%[560..1520] 88%[300..900]"
       padding="12"
       background={@Mods/StardewUI/Sprites/ControlBorder}>
    <lane orientation="vertical" layout="stretch stretch" horizontal-content-alignment="middle">
        <banner background={@Mods/StardewUI/Sprites/BannerBackground}
                background-border-thickness="48, 0"
                padding="12"
                text={Title} />
        <label margin="0, 6, 0, 0"
               color="#4a2c10"
               text={Subtitle}
               horizontal-alignment="middle" />
        <lane orientation="vertical" layout="stretch stretch" margin="0, 8, 0, 0">
            <lane orientation="horizontal" vertical-content-alignment="middle" layout="100% content" margin="0, 0, 0, 4">
                <lane *repeat={Tabs} orientation="horizontal" layout="content content">
                    <button *if={Unlocked}
                            layout="content content"
                            margin="0, 0, 6, 0"
                            padding="10, 4"
                            text={DisplayName}
                            opacity={Opacity}
                            tooltip={Tooltip}
                            click=|^SelectTab(this)| />
                    <frame *if={Locked}
                           layout="content content"
                           margin="0, 0, 6, 0"
                           padding="10, 4"
                           opacity={Opacity}
                           tooltip={Tooltip}
                           background={@Mods/StardewUI/Sprites/ControlBorder}>
                        <label color="#5a3a1a" text={DisplayName} />
                    </frame>
                </lane>
                <label color="#6b3f19"
                       scale="0.8"
                       text={ActiveTabLockLabel} />
            </lane>
            <frame *if={ShowLockedNotice}
                   layout="100% content"
                   margin="0, 0, 0, 4"
                   padding="6"
                   background={@Mods/StardewUI/Sprites/ControlBorder}>
                <label color="#8a3b1a" layout="100% content" text={LockedNoticeText} />
            </frame>
            <lane orientation="horizontal" layout="stretch stretch">
                <lane orientation="vertical" layout="28%[200..280] stretch" margin="0, 0, 8, 0">
                    <scrollable layout="stretch stretch" peeking="128" scrollbar-margin="-48, 0, 0, 0">
                        <lane orientation="vertical" layout="stretch content" padding="0, 0, 48, 0">
                            <lane orientation="horizontal" vertical-content-alignment="middle" layout="100% content" margin="0, 0, 0, 4">
                                <image sprite={@Mods/StardewGenetics.Base/Sprites/carriers:1} layout="26px 26px" margin="0, 0, 6, 0" />
                                <label font="dialogue" color="#4a2c10" layout="stretch content" text={PickerHeader} />
                            </lane>
                            <button *repeat={PickerRoles}
                                    layout="100% content"
                                    margin="0, 0, 0, 2"
                                    padding="6, 3"
                                    text={DisplayName}
                                    opacity={Opacity}
                                    click=|^SelectPickerRole(this)| />
                            <lane orientation="horizontal" vertical-content-alignment="middle" layout="100% content" margin="0, 3, 0, 2">
                                <button *repeat={SourceFilters}
                                        layout="content content"
                                        margin="0, 0, 4, 0"
                                        padding="6, 2"
                                        text={DisplayName}
                                        opacity={Opacity}
                                        click=|^SelectSourceFilter(this)| />
                            </lane>
                            <textinput text={<>PickerSearchText}
                                       placeholder={PickerSearchPlaceholder}
                                       background={@Mods/StardewUI/Sprites/ControlBorder}
                                       layout="100% 40px"
                                       focusable="true" />
                            <button layout="100% content"
                                    margin="0, 3, 0, 2"
                                    padding="6, 2"
                                    text={ShowUnavailableLabel}
                                    click=|^ToggleShowUnavailable()| />
                            <label color="#5a3a1a" scale="0.78" margin="0, 0, 0, 2" layout="100% content" text={PickerSectionHeader} />
                            <frame *repeat={PickerEntries}
                                   layout="100% content"
                                   margin="0, 0, 0, 4"
                                   padding="6"
                                   background={@Mods/StardewUI/Sprites/ControlBorder}
                                   opacity={Opacity}>
                                <lane orientation="vertical" layout="100% content">
                                    <lane orientation="horizontal" vertical-content-alignment="middle" layout="100% content">
                                        <label color="#8a3b1a" text={DisplayPrefix} />
                                        <image *if={IsLoadedCarrier}
                                               sprite={@Mods/StardewGenetics.Base/Sprites/carriers:1}
                                               layout="24px 24px"
                                               margin="0, 0, 4, 0" />
                                        <image *if={IsBlankCarrier}
                                               sprite={@Mods/StardewGenetics.Base/Sprites/carriers:0}
                                               layout="24px 24px"
                                               margin="0, 0, 4, 0" />
                                        <image *if={IsMaterial}
                                               sprite={@Mods/StardewGenetics.Base/Sprites/codex:sprout}
                                               layout="24px 24px"
                                               margin="0, 0, 4, 0" />
                                        <label color="#4a2c10" layout="stretch content" text={DisplayLine} />
                                    </lane>
                                    <label color="#6b3f19" scale="0.74" layout="100% content" text={SummaryLabel} />
                                    <lane orientation="horizontal" layout="100% content" margin="0, 1, 0, 0">
                                        <label color="#7a4a21" scale="0.72" text={SourceBadge} />
                                        <label *if={HasStatusLabel}
                                               color="#8a3b1a"
                                               scale="0.72"
                                               margin="6, 0, 0, 0"
                                               layout="stretch content"
                                               text={StatusLabel} />
                                    </lane>
                                    <button *if={Available}
                                            layout="100% content"
                                            margin="0, 2, 0, 0"
                                            padding="6, 2"
                                            text={SelectLabel}
                                            click=|^SelectEntry(this)| />
                                </lane>
                            </frame>
                            <label *if={IsPickerEmpty}
                                   color="#5a3a1a"
                                   layout="100% content"
                                   text={PickerEmptyMessage} />
                        </lane>
                    </scrollable>
                </lane>
                <lane orientation="vertical" layout="36%[220..440] stretch" margin="0, 0, 8, 0">
                    <scrollable layout="stretch stretch" peeking="128" scrollbar-margin="-48, 0, 0, 0">
                        <lane orientation="vertical" layout="stretch content" padding="0, 0, 48, 0">
                            <lane orientation="horizontal" vertical-content-alignment="middle" layout="100% content" margin="0, 0, 0, 4">
                                <image sprite={@Mods/StardewGenetics.Base/Sprites/codex:chromosome} layout="26px 26px" margin="0, 0, 6, 0" />
                                <label font="dialogue" color="#4a2c10" layout="stretch content" text={StructureHeader} />
                            </lane>
                            <frame layout="100% content"
                                   padding="6"
                                   margin="0, 0, 0, 4"
                                   background={@Mods/StardewUI/Sprites/ControlBorder}>
                                <lane orientation="vertical" layout="100% content">
                                    <label *if={ShowStructurePlaceholder}
                                           color="#5a3a1a"
                                           layout="100% content"
                                           text={StructureNotice} />
                                    <lane *if={HasStructureMaterial} orientation="vertical" layout="100% content">
                                        <label color="#4a2c10" layout="100% content" text={StructureMaterialLine} />
                                        <label color="#6b3f19" scale="0.78" layout="100% content" text={StructureSpeciesLine} />
                                        <label color="#6b3f19" scale="0.78" layout="100% content" text={StructurePloidyLine} />
                                        <label color="#5a3a1a" scale="0.78" layout="100% content" text={StructureSummary} />
                                    </lane>
                                </lane>
                            </frame>
                            <lane orientation="horizontal" layout="100% content" margin="0, 0, 0, 3">
                                <button *repeat={StructureViews}
                                        layout="content content"
                                        margin="0, 0, 4, 0"
                                        padding="8, 3"
                                        text={DisplayName}
                                        opacity={Opacity}
                                        click=|^SelectStructureView(this)| />
                            </lane>
                            <textinput text={<>StructureSearchText}
                                       placeholder={StructureSearchPlaceholder}
                                       background={@Mods/StardewUI/Sprites/ControlBorder}
                                       layout="100% 40px"
                                       focusable="true" />
                            <lane *if={ShowLocusFilter} orientation="horizontal" layout="100% content" margin="0, 3, 0, 2">
                                <button *repeat={LocusFilters}
                                        layout="content content"
                                        margin="0, 0, 4, 0"
                                        padding="6, 2"
                                        text={DisplayName}
                                        opacity={Opacity}
                                        click=|^SelectLocusFilter(this)| />
                            </lane>
                            <label *if={HasStructureNotice}
                                   color="#8a3b1a"
                                   scale="0.78"
                                   layout="100% content"
                                   text={StructureNotice} />
                            <frame layout="100% content"
                                   padding="6"
                                   background={@Mods/StardewUI/Sprites/ControlBorder}>
                                <lane orientation="vertical" layout="100% content">
                                    <lane *if={ShowChromosomeView} orientation="vertical" layout="100% content">
                                        <label *if={HasChromosomeNotice}
                                               color="#7a4a21"
                                               scale="0.78"
                                               layout="100% content"
                                               text={ChromosomeNotice} />
                                        <frame *repeat={Chromosomes}
                                               layout="100% content"
                                               margin="0, 0, 0, 3"
                                               padding="6"
                                               background={@Mods/StardewUI/Sprites/ControlBorder}
                                               opacity={Opacity}>
                                            <lane orientation="vertical" layout="100% content">
                                                <label color="#4a2c10" layout="100% content" text={TitleText} />
                                                <label *if={HasSpecialLabel} color="#8a3b1a" scale="0.74" layout="100% content" text={SpecialLabel} />
                                                <label *if={HasNote} color="#7a4a21" scale="0.74" layout="100% content" text={Note} />
                                                <button layout="content content"
                                                        margin="0, 2, 0, 0"
                                                        padding="6, 2"
                                                        text={SelectLabel}
                                                        click=|^SelectChromosome(this)| />
                                            </lane>
                                        </frame>
                                    </lane>
                                    <lane *if={ShowLocusView} orientation="vertical" layout="100% content">
                                        <label *if={HasLocusNotice}
                                               color="#7a4a21"
                                               scale="0.78"
                                               layout="100% content"
                                               text={LocusNotice} />
                                        <frame *repeat={LocusRows}
                                               layout="100% content"
                                               margin="0, 0, 0, 3"
                                               padding="6"
                                               background={@Mods/StardewUI/Sprites/ControlBorder}
                                               opacity={Opacity}>
                                            <lane orientation="vertical" layout="100% content">
                                                <label color="#4a2c10" layout="100% content" text={TitleText} />
                                                <label color="#6b3f19" scale="0.76" layout="100% content" text={AddressLabel} />
                                                <label color="#5a3a1a" scale="0.76" layout="100% content" text={ReferenceLabel} />
                                                <label color="#4a2c10" scale="0.78" layout="100% content" text={StateLabel} />
                                                <label color="#6b3f19" scale="0.74" layout="100% content" text={AssociatedTraitsLabel} />
                                                <lane orientation="vertical" layout="100% content" margin="0, 2, 0, 0">
                                                    <button layout="100% content" margin="0, 0, 0, 2" padding="6, 2" text={LocateChromosomeLabel}
                                                            click=|^LocateLocusChromosome(this)| />
                                                    <button layout="100% content" margin="0, 0, 0, 2" padding="6, 2" text={LocateTraitsLabel}
                                                            click=|^LocateLocusTraits(this)| />
                                                    <button layout="100% content" padding="6, 2" text={HighlightLabel}
                                                            click=|^SelectLocusRow(this)| />
                                                </lane>
                                            </lane>
                                        </frame>
                                        <label color="#6b3f19" scale="0.8" margin="0, 3, 0, 2" layout="100% content" text={AddressesHeader} />
                                        <frame *repeat={AddressRows}
                                               layout="100% content"
                                               margin="0, 0, 0, 3"
                                               padding="6"
                                               background={@Mods/StardewUI/Sprites/ControlBorder}
                                               opacity={Opacity}>
                                            <lane orientation="vertical" layout="100% content">
                                                <label color="#4a2c10" layout="100% content" text={AddressLabel} />
                                                <label color="#5a3a1a" scale="0.76" layout="100% content" text={AlleleAndStateLine} />
                                                <label *if={HasUnavailableReason} color="#8a3b1a" scale="0.74" layout="100% content" text={UnavailableReason} />
                                                <button layout="content content"
                                                        margin="0, 2, 0, 0"
                                                        padding="6, 2"
                                                        text={ActionLabel}
                                                        click=|^SelectLocusAddress(this)| />
                                            </lane>
                                        </frame>
                                    </lane>
                                    <lane *if={ShowTraitView} orientation="vertical" layout="100% content">
                                        <label *if={HasTraitNotice}
                                               color="#7a4a21"
                                               scale="0.78"
                                               layout="100% content"
                                               text={TraitNotice} />
                                        <frame *repeat={TraitRows}
                                               layout="100% content"
                                               margin="0, 0, 0, 3"
                                               padding="6"
                                               background={@Mods/StardewUI/Sprites/ControlBorder}
                                               opacity={Opacity}>
                                            <lane orientation="vertical" layout="100% content">
                                                <label color="#4a2c10" layout="100% content" text={TitleText} />
                                                <label color="#4a2c10" scale="0.8" layout="100% content" text={TypeAndValueLine} />
                                                <label *if={HasDescription} color="#7a4a21" scale="0.74" layout="100% content" text={Description} />
                                                <label color="#6b3f19" scale="0.74" layout="100% content" text={RelatedLociLabel} />
                                                <label *if={HasPolygenicLabel} color="#8a3b1a" scale="0.74" layout="100% content" text={PolygenicLabel} />
                                                <button *if={CanLocateLoci}
                                                        layout="content content"
                                                        margin="0, 2, 0, 0"
                                                        padding="6, 2"
                                                        text={LocateLabel}
                                                        click=|^LocateTraitLoci(this)| />
                                            </lane>
                                        </frame>
                                    </lane>
                                </lane>
                            </frame>
                        </lane>
                    </scrollable>
                </lane>
                <lane orientation="vertical" layout="stretch stretch">
                    <lane orientation="horizontal" vertical-content-alignment="middle" layout="100% content" margin="0, 0, 0, 4">
                        <image sprite={@Mods/StardewGenetics.Base/Sprites/breeding:flask} layout="26px 26px" margin="0, 0, 6, 0" />
                        <label *if={ShowExtractionPlan} font="dialogue" color="#4a2c10" text={ExtractionPlanHeader} />
                        <label *if={ShowEditingPlan} font="dialogue" color="#4a2c10" text={EditingPlanHeader} />
                    </lane>
                    <frame layout="stretch stretch"
                           padding="8, 8, 56, 12"
                           background={@Mods/StardewUI/Sprites/ControlBorder}>
                        <scrollable layout="stretch stretch" peeking="128" scrollbar-margin="4, 0, 0, 0">
                            <lane orientation="vertical" layout="stretch content">
                                <lane *if={ShowExtractionPlan} orientation="vertical" layout="100% content">
                                    <label font="dialogue" color="#6b3f19" layout="100% content" text={DonorLabel} />
                                    <label color="#4a2c10" scale="0.78" layout="100% content" text={DonorSummary} />
                                    <label font="dialogue" color="#6b3f19" margin="0, 3, 0, 0" layout="100% content" text={BlankLabel} />
                                    <label color="#4a2c10" scale="0.78" layout="100% content" text={BlankSummary} />
                                    <label *if={ShowAutoBlankHint} color="#7a4a21" scale="0.74" layout="100% content" text={AutoBlankHint} />
                                    <button layout="content content"
                                            margin="0, 2, 0, 0"
                                            padding="6, 2"
                                            text={UseAutoBlankLabel}
                                            click=|^SelectBlankAuto()| />
                                    <label font="dialogue" color="#6b3f19" margin="0, 4, 0, 0" layout="100% content" text={ExtractionListHeader} />
                                    <label color="#7a4a21" scale="0.74" layout="100% content" text={ExtractionLimitNotice} />
                                    <label *if={IsExtractionListEmpty} color="#5a3a1a" scale="0.76" layout="100% content" text={ExtractionEmptyMessage} />
                                    <frame *repeat={ExtractionList}
                                           layout="100% content"
                                           margin="0, 0, 0, 3"
                                           padding="6"
                                           background={@Mods/StardewUI/Sprites/ControlBorder}>
                                        <lane orientation="vertical" layout="100% content">
                                            <label color="#4a2c10" layout="100% content" text={DisplayLine} />
                                            <button layout="content content"
                                                    margin="0, 2, 0, 0"
                                                    padding="6, 2"
                                                    text={RemoveLabel}
                                                    click=|^RemoveExtractionTarget(this)| />
                                        </lane>
                                    </frame>
                                    <label font="dialogue" color="#6b3f19" margin="0, 4, 0, 0" layout="100% content" text={OutputLabel} />
                                    <lane orientation="horizontal" layout="100% content" margin="0, 2, 0, 0">
                                        <button *repeat={ExtractionOutputOptions}
                                                layout="content content"
                                                margin="0, 0, 4, 0"
                                                padding="6, 2"
                                                text={DisplayName}
                                                opacity={Opacity}
                                                click=|^SelectOutput(this)| />
                                    </lane>
                                </lane>
                                <lane *if={ShowEditingPlan} orientation="vertical" layout="100% content">
                                    <label font="dialogue" color="#6b3f19" layout="100% content" text={TargetLabel} />
                                    <label color="#4a2c10" scale="0.78" layout="100% content" text={TargetSummary} />
                                    <label font="dialogue" color="#6b3f19" margin="0, 4, 0, 0" layout="100% content" text={ModificationsLabel} />
                                    <label color="#4a2c10" scale="0.78" layout="100% content" text={PlannedModificationCountText} />
                                    <label *if={HasInvalidModificationCount} color="#8a3b1a" scale="0.74" layout="100% content" text={InvalidModificationCountText} />
                                    <button layout="content content"
                                            margin="0, 2, 0, 0"
                                            padding="6, 2"
                                            text={ClearModificationsLabel}
                                            click=|^ClearModifications()| />
                                    <label *if={IsModificationsEmpty} color="#5a3a1a" scale="0.76" margin="0, 2, 0, 0" layout="100% content" text={ModificationsEmptyMessage} />
                                    <frame *repeat={Modifications}
                                           layout="100% content"
                                           margin="0, 0, 0, 3"
                                           padding="6"
                                           background={@Mods/StardewUI/Sprites/ControlBorder}
                                           opacity={Opacity}>
                                        <lane orientation="vertical" layout="100% content">
                                            <lane orientation="horizontal" vertical-content-alignment="middle" layout="100% content">
                                                <label color="#8a3b1a" text={DisplayPrefix} />
                                                <label color="#4a2c10" layout="stretch content" text={AddressLabel} />
                                            </lane>
                                            <lane orientation="horizontal" layout="100% content" margin="0, 1, 0, 0">
                                                <label color="#9a2a1a" scale="0.78" text={BeforeLabel} />
                                                <label color="#7a4a21" scale="0.78" margin="4, 0" text={ArrowLabel} />
                                                <label color="#1a6b2a" scale="0.78" text={AfterLabel} />
                                            </lane>
                                            <label color="#6b3f19" scale="0.74" layout="100% content" text={CarrierLabel} />
                                            <label *if={HasStatusLabel} color="#8a3b1a" scale="0.74" layout="100% content" text={StatusLabel} />
                                            <lane orientation="horizontal" layout="100% content" margin="0, 2, 0, 0">
                                                <button layout="content content" padding="6, 2" text={SelectLabel}
                                                        click=|^SelectModification(this)| />
                                                <button layout="content content" margin="4, 0, 0, 0" padding="6, 2" text={RemoveLabel}
                                                        click=|^RemoveModification(this)| />
                                            </lane>
                                        </lane>
                                    </frame>
                                    <label font="dialogue" color="#6b3f19" margin="0, 4, 0, 0" layout="100% content" text={OutputLabel} />
                                    <lane orientation="horizontal" layout="100% content" margin="0, 2, 0, 0">
                                        <button *repeat={EditingOutputOptions}
                                                layout="content content"
                                                margin="0, 0, 4, 0"
                                                padding="6, 2"
                                                text={DisplayName}
                                                opacity={Opacity}
                                                click=|^SelectOutput(this)| />
                                    </lane>
                                </lane>
                                <button layout="100% content"
                                        margin="0, 6, 0, 0"
                                        padding="8, 4"
                                        text={PreviewLabel}
                                        click=|^Preview()| />
                                <frame *if={ShowExecuteConfirmation}
                                       layout="100% content"
                                       margin="0, 4, 0, 0"
                                       padding="6"
                                       background={@Mods/StardewUI/Sprites/ControlBorder}>
                                    <lane orientation="vertical" layout="100% content">
                                        <label color="#8a3b1a" scale="0.78" layout="100% content" text={ExecuteConfirmationText} />
                                        <lane orientation="horizontal" layout="100% content" margin="0, 3, 0, 0">
                                            <button layout="content content" padding="6, 2" text={ConfirmExecuteLabel}
                                                    click=|^ConfirmExecute()| />
                                            <button layout="content content" margin="4, 0, 0, 0" padding="6, 2" text={CancelExecuteLabel}
                                                    click=|^CancelExecute()| />
                                        </lane>
                                    </lane>
                                </frame>
                                <button *if={CanRequestExecute}
                                        layout="100% content"
                                        margin="0, 4, 0, 0"
                                        padding="8, 4"
                                        text={ExecuteReviewLabel}
                                        click=|^BeginExecute()| />
                                <label font="dialogue" color="#4a2c10" margin="0, 6, 0, 2" layout="100% content" text={PreviewHeader} />
                                <label *if={ShowPreviewStaleNotice} color="#8a3b1a" scale="0.76" layout="100% content" text={PreviewStaleNoticeText} />
                                <label *if={ShowPreviewEmpty} color="#5a3a1a" scale="0.78" layout="100% content" text={PreviewEmptyMessage} />
                                <frame *if={HasPreview}
                                       layout="100% content"
                                       padding="6"
                                       background={@Mods/StardewUI/Sprites/ControlBorder}>
                                    <lane orientation="vertical" layout="100% content">
                                        <label color="#4a2c10" scale="0.78" layout="100% content" text={PreviewStatusText} />
                                        <label *if={HasPreviewExpectedResult} font="dialogue" color="#6b3f19" margin="0, 2, 0, 0" layout="100% content" text={PreviewResultHeader} />
                                        <lane *if={HasPreviewExpectedResult} orientation="horizontal" vertical-content-alignment="middle" layout="100% content">
                                            <image *if={ShowExtractionPlan}
                                                   sprite={@Mods/StardewGenetics.Base/Sprites/carriers:1}
                                                   layout="30px 30px"
                                                   margin="0, 0, 6, 0" />
                                            <image *if={ShowEditingPlan}
                                                   sprite={@Mods/StardewGenetics.Base/Sprites/codex:sprout}
                                                   layout="30px 30px"
                                                   margin="0, 0, 6, 0" />
                                            <label color="#4a2c10" scale="0.78" layout="stretch content" text={PreviewResultText} />
                                        </lane>
                                        <label color="#5a3a1a" scale="0.76" layout="100% content" text={PreviewTargetText} />
                                        <label color="#4a2c10" scale="0.78" layout="100% content" text={PreviewGoldBaseText} />
                                        <label color="#4a2c10" scale="0.78" layout="100% content" text={PreviewSurchargeText} />
                                        <label color="#4a2c10" scale="0.78" layout="100% content" text={PreviewMultiplierText} />
                                        <label color="#4a2c10" layout="100% content" text={PreviewGoldFinalText} />
                                        <label color="#5a3a1a" scale="0.76" layout="100% content" text={PreviewSourceCostText} />
                                        <label color="#5a3a1a" scale="0.76" layout="100% content" text={PreviewBlankCostText} />
                                        <label color="#5a3a1a" scale="0.76" layout="100% content" text={PreviewCarrierCostText} />
                                        <lane *if={HasPreviewExpectedResult} orientation="vertical" layout="100% content">
                                            <label font="dialogue" color="#6b3f19" margin="0, 4, 0, 0" layout="100% content" text={PreviewChangesHeader} />
                                            <frame *repeat={PreviewChanges}
                                                   layout="100% content"
                                                   margin="0, 0, 0, 2"
                                                   padding="4"
                                                   background={@Mods/StardewUI/Sprites/ControlBorder}>
                                                <lane orientation="vertical" layout="100% content">
                                                    <label color="#4a2c10" scale="0.76" layout="100% content" text={AddressLabel} />
                                                    <lane orientation="horizontal" layout="100% content">
                                                        <label color="#9a2a1a" scale="0.78" text={BeforeLabel} />
                                                        <label color="#7a4a21" scale="0.78" margin="4, 0" text={ArrowLabel} />
                                                        <label color="#1a6b2a" scale="0.78" text={AfterLabel} />
                                                    </lane>
                                                </lane>
                                            </frame>
                                            <label *if={ShowPreviewChangesNotice} color="#7a4a21" scale="0.74" layout="100% content" text={PreviewChangesNotice} />
                                            <label font="dialogue" color="#6b3f19" margin="0, 4, 0, 0" layout="100% content" text={PreviewTraitsHeader} />
                                            <frame *repeat={PreviewTraits}
                                                   layout="100% content"
                                                   margin="0, 0, 0, 2"
                                                   padding="4"
                                                   background={@Mods/StardewUI/Sprites/ControlBorder}>
                                                <lane orientation="vertical" layout="100% content">
                                                    <label color="#4a2c10" scale="0.78" layout="100% content" text={TitleText} />
                                                    <label color="#5a3a1a" scale="0.76" layout="100% content" text={TypeAndValueLine} />
                                                    <label *if={HasChangedLabel} color="#1a6b2a" scale="0.74" layout="100% content" text={ChangedLabel} />
                                                </lane>
                                            </frame>
                                            <label *if={ShowPreviewTraitsNotice} color="#7a4a21" scale="0.74" layout="100% content" text={PreviewTraitsNotice} />
                                            <lane *if={ShowPreviewUsesSection} orientation="vertical" layout="100% content">
                                                <label font="dialogue" color="#6b3f19" margin="0, 4, 0, 0" layout="100% content" text={PreviewUsesHeader} />
                                                <label *repeat={PreviewUseRows} color="#4a2c10" scale="0.76" layout="100% content" text={DisplayLine} />
                                                <label *if={ShowPreviewUsesNotice} color="#7a4a21" scale="0.74" layout="100% content" text={PreviewUsesNotice} />
                                            </lane>
                                            <label font="dialogue" color="#6b3f19" margin="0, 4, 0, 0" layout="100% content" text={PreviewPoliciesHeader} />
                                            <label *if={ShowPreviewNoPolicies} color="#5a3a1a" scale="0.76" layout="100% content" text={PreviewNoPoliciesText} />
                                            <label *repeat={PreviewPolicies}
                                                   color="#5a3a1a"
                                                   scale="0.74"
                                                   opacity={Opacity}
                                                   layout="100% content"
                                                   text={DisplayLine} />
                                        </lane>
                                    </lane>
                                </frame>
                            </lane>
                        </scrollable>
                    </frame>
                </lane>
            </lane>
            <frame layout="100% content"
                   margin="0, 8, 0, 0"
                   padding="8"
                   background={@Mods/StardewUI/Sprites/ControlBorder}>
                <lane orientation="vertical" layout="100% content">
                    <frame *if={ShowReadOnlyNotice}
                           layout="100% content"
                           margin="0, 0, 0, 3"
                           padding="4"
                           background={@Mods/StardewUI/Sprites/ControlBorder}>
                        <lane orientation="horizontal" vertical-content-alignment="middle" layout="100% content">
                            <label font="dialogue" color="#8a3b1a" text={ReadOnlyHeader} />
                            <label color="#7a4a21" scale="0.78" margin="6, 0, 0, 0" layout="stretch content" text={ReadOnlyReason} />
                        </lane>
                    </frame>
                    <lane orientation="horizontal" layout="100% content">
                        <label color="#4a2c10" scale="0.8" text={SkillLabel} />
                        <label color="#6b3f19" scale="0.8" margin="10, 0, 0, 0" layout="stretch content" text={ProfessionLabel} />
                    </lane>
                    <lane orientation="vertical" layout="100% content">
                        <label color="#6b3f19" scale="0.74" layout="100% content" text={ExtractionUnlockLabel} />
                        <label color="#6b3f19" scale="0.74" layout="100% content" text={EditingUnlockLabel} />
                    </lane>
                    <label color="#5a3a1a" scale="0.74" layout="100% content" text={FeeParametersLabel} />
                    <lane orientation="horizontal" vertical-content-alignment="middle" layout="100% content">
                        <label *if={HasStatus} color="#4a2c10" scale="0.8" layout="stretch content" text={StatusLabel} />
                        <label *if={ShowSuccessBadge} color="#1a6b2a" opacity={SuccessBadgeOpacity} text={SuccessBadgeLabel} margin="6, 0, 0, 0" />
                    </lane>
                    <label *if={HasError} color="#9a2a1a" scale="0.78" layout="100% content" text={LastErrorLabel} />
                </lane>
            </frame>
        </lane>
    </lane>
</frame>
