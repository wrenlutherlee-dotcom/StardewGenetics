<lane orientation="vertical" horizontal-content-alignment="middle">
    <banner background={@Mods/StardewUI/Sprites/BannerBackground}
            background-border-thickness="48, 0"
            padding="12"
            text={Title} />
    <label margin="0, 8, 0, 0"
           color="#4a2c10"
           text={Subtitle}
           horizontal-alignment="middle" />
    <frame layout="96%[980..1440] 88%[480..820]"
           margin="0, 12, 0, 0"
           padding="14"
           background={@Mods/StardewUI/Sprites/ControlBorder}>
        <lane orientation="horizontal" layout="stretch stretch">
            <lane orientation="vertical" layout="196px stretch" margin="0, 0, 8, 0">
                <lane orientation="horizontal" vertical-content-alignment="middle" margin="0, 0, 0, 4">
                    <image sprite={@Mods/StardewGenetics.Base/Sprites/codex:bank} layout="28px 28px" margin="0, 0, 6, 0" />
                    <label font="dialogue" color="#4a2c10" text={ViewsHeader} />
                </lane>
                <button *repeat={Views}
                        layout="stretch content"
                        margin="0, 0, 0, 3"
                        padding="8, 4"
                        text={DisplayName}
                        opacity={Opacity}
                        click=|^SelectView(this)| />
                <button layout="stretch content"
                        margin="0, 6, 0, 6"
                        padding="8, 4"
                        text={ClearFiltersLabel}
                        click=|^ClearFilters()| />
                <scrollable layout="stretch stretch" peeking="128">
                    <lane orientation="vertical" layout="stretch content">
                        <label font="dialogue" color="#4a2c10" text={FiltersHeader} />
                        <label margin="0, 4, 0, 2" font="dialogue" color="#6b3f19" text={GroupModeHeader} />
                        <button *repeat={GroupModes}
                                layout="stretch content"
                                margin="0, 0, 0, 2"
                                padding="8, 3"
                                text={DisplayName}
                                opacity={Opacity}
                                click=|^SelectGroupMode(this)| />
                        <label margin="0, 4, 0, 2" font="dialogue" color="#6b3f19" text={SortHeader} />
                        <button *repeat={SortModes}
                                layout="stretch content"
                                margin="0, 0, 0, 2"
                                padding="8, 3"
                                text={DisplayName}
                                opacity={Opacity}
                                click=|^SelectSort(this)| />
                        <lane *if={HasSpeciesFilter} orientation="vertical" layout="stretch content">
                            <label margin="0, 6, 0, 2" font="dialogue" color="#6b3f19" text={SpeciesHeader} />
                            <button *repeat={SpeciesFilters}
                                    layout="stretch content"
                                    margin="0, 0, 0, 2"
                                    padding="8, 3"
                                    text={DisplayName}
                                    opacity={Opacity}
                                    click=|^SelectSpecies(this)| />
                        </lane>
                        <lane *if={HasGroupFilter} orientation="vertical" layout="stretch content">
                            <label margin="0, 4, 0, 2" font="dialogue" color="#6b3f19" text={GroupHeader} />
                            <button *repeat={GroupFilters}
                                    layout="stretch content"
                                    margin="0, 0, 0, 2"
                                    padding="8, 3"
                                    text={DisplayName}
                                    opacity={Opacity}
                                    click=|^SelectGroup(this)| />
                        </lane>
                        <lane *if={HasQualityFilter} orientation="vertical" layout="stretch content">
                            <label margin="0, 4, 0, 2" font="dialogue" color="#6b3f19" text={QualityHeader} />
                            <button *repeat={QualityFilters}
                                    layout="stretch content"
                                    margin="0, 0, 0, 2"
                                    padding="8, 3"
                                    text={DisplayName}
                                    opacity={Opacity}
                                    click=|^SelectQuality(this)| />
                        </lane>
                        <lane *if={HasPloidyFilter} orientation="vertical" layout="stretch content">
                            <label margin="0, 4, 0, 2" font="dialogue" color="#6b3f19" text={PloidyHeader} />
                            <button *repeat={PloidyFilters}
                                    layout="stretch content"
                                    margin="0, 0, 0, 2"
                                    padding="8, 3"
                                    text={DisplayName}
                                    opacity={Opacity}
                                    click=|^SelectPloidy(this)| />
                        </lane>
                        <lane *if={HasLineageFilter} orientation="vertical" layout="stretch content">
                            <label margin="0, 4, 0, 2" font="dialogue" color="#6b3f19" text={LineageHeader} />
                            <button *repeat={LineageFilters}
                                    layout="stretch content"
                                    margin="0, 0, 0, 2"
                                    padding="8, 3"
                                    text={DisplayName}
                                    opacity={Opacity}
                                    click=|^SelectLineage(this)| />
                        </lane>
                        <lane *if={HasGenerationFilter} orientation="vertical" layout="stretch content">
                            <label margin="0, 4, 0, 2" font="dialogue" color="#6b3f19" text={GenerationHeader} />
                            <button *repeat={GenerationFilters}
                                    layout="stretch content"
                                    margin="0, 0, 0, 2"
                                    padding="8, 3"
                                    text={DisplayName}
                                    opacity={Opacity}
                                    click=|^SelectGeneration(this)| />
                        </lane>
                        <lane *if={HasTraitFilter} orientation="vertical" layout="stretch content">
                            <label margin="0, 4, 0, 2" font="dialogue" color="#6b3f19" text={TraitHeader} />
                            <button *repeat={TraitFilters}
                                    layout="stretch content"
                                    margin="0, 0, 0, 2"
                                    padding="8, 3"
                                    text={DisplayName}
                                    opacity={Opacity}
                                    click=|^SelectTrait(this)| />
                        </lane>
                        <lane *if={HasUseFilter} orientation="vertical" layout="stretch content">
                            <label margin="0, 4, 0, 2" font="dialogue" color="#6b3f19" text={UseFilterHeader} />
                            <button *repeat={UseFilters}
                                    layout="stretch content"
                                    margin="0, 0, 0, 2"
                                    padding="8, 3"
                                    text={DisplayName}
                                    opacity={Opacity}
                                    click=|^SelectUse(this)| />
                            <label margin="0, 4, 0, 2" font="dialogue" color="#6b3f19" text={MinGradeHeader} />
                            <button *repeat={MinGradeFilters}
                                    layout="stretch content"
                                    margin="0, 0, 0, 2"
                                    padding="8, 3"
                                    text={DisplayName}
                                    opacity={Opacity}
                                    click=|^SelectMinGrade(this)| />
                            <label margin="0, 4, 0, 2" font="dialogue" color="#6b3f19" text={EvaluationStatusHeader} />
                            <button *repeat={EvaluationStatusFilters}
                                    layout="stretch content"
                                    margin="0, 0, 0, 2"
                                    padding="8, 3"
                                    text={DisplayName}
                                    opacity={Opacity}
                                    click=|^SelectEvaluationStatus(this)| />
                            <label margin="0, 4, 0, 2" font="dialogue" color="#6b3f19" text={UseSortHeader} />
                            <button *repeat={UseSortOptions}
                                    layout="stretch content"
                                    margin="0, 0, 0, 2"
                                    padding="8, 3"
                                    text={DisplayName}
                                    opacity={Opacity}
                                    click=|^SelectUseSort(this)| />
                        </lane>
                    </lane>
                </scrollable>
            </lane>
            <lane orientation="vertical" layout="230px stretch" margin="0, 0, 8, 0">
                <lane orientation="horizontal" vertical-content-alignment="middle" margin="0, 0, 0, 4">
                    <image sprite={@Mods/StardewGenetics.Base/Sprites/codex:notebook} layout="28px 28px" margin="0, 0, 6, 0" />
                    <label font="dialogue" color="#4a2c10" layout="stretch content" text={InventoryHeader} />
                </lane>
                <button layout="stretch content"
                        margin="0, 0, 0, 4"
                        padding="6, 4"
                        text={DepositAllLabel}
                        click=|^DepositAll()| />
                <frame layout="stretch stretch"
                       padding="6"
                       background={@Mods/StardewUI/Sprites/ControlBorder}>
                    <scrollable layout="stretch stretch" peeking="128">
                        <lane orientation="vertical" layout="stretch content">
                            <frame *repeat={InventoryItems}
                                   layout="stretch content"
                                   margin="0, 0, 0, 4"
                                   padding="6"
                                   background={@Mods/StardewUI/Sprites/ControlBorder}
                                   opacity={Opacity}>
                                <lane orientation="vertical" layout="stretch content">
                                    <label color="#4a2c10" layout="stretch content" text={DisplayLine} />
                                    <label color="#7a4a21" scale="0.75" layout="stretch content" text={StatusLabel} />
                                    <button *if={CanDeposit}
                                            layout="stretch content"
                                            margin="0, 3, 0, 0"
                                            padding="6, 2"
                                            text={DepositStackLabel}
                                            click=|^DepositStack(this)| />
                                    <button *if={CanDeposit}
                                            layout="stretch content"
                                            margin="0, 2, 0, 0"
                                            padding="6, 2"
                                            text={DepositOneLabel}
                                            click=|^DepositOne(this)| />
                                </lane>
                            </frame>
                            <label *if={IsInventoryEmpty}
                                   color="#5a3a1a"
                                   layout="stretch content"
                                   text={InventoryEmptyMessage} />
                        </lane>
                    </scrollable>
                </frame>
            </lane>
            <lane orientation="vertical" layout="stretch stretch" margin="0, 0, 8, 0">
                <textinput text={<>SearchText}
                           placeholder={SearchPlaceholder}
                           background={@Mods/StardewUI/Sprites/ControlBorder}
                           layout="stretch 44px"
                           focusable="true" />
                <label color="#5a3a1a"
                       scale="0.8"
                       margin="0, 4, 0, 2"
                       text={EntriesHeader} />
                <lane orientation="horizontal" vertical-content-alignment="middle" margin="0, 0, 0, 4">
                    <button layout="content content"
                            padding="6, 2"
                            text={PreviousPageLabel}
                            click=|^PreviousPage()| />
                    <label color="#5a3a1a"
                           scale="0.8"
                           margin="8, 0"
                           layout="stretch content"
                           text={PageInfo} />
                    <button layout="content content"
                            padding="6, 2"
                            text={NextPageLabel}
                            click=|^NextPage()| />
                </lane>
                <label font="dialogue" color="#4a2c10" margin="0, 2, 0, 2" text={BankHeader} />
                <frame *if={HasEntries}
                       layout="stretch stretch"
                       padding="6"
                       background={@Mods/StardewUI/Sprites/ControlBorder}>
                    <scrollable layout="stretch stretch" peeking="128">
                        <lane orientation="vertical" layout="stretch content">
                            <button *repeat={Entries}
                                    layout="stretch content"
                                    margin="0, 0, 0, 4"
                                    padding="8, 4"
                                    text={DisplayLine}
                                    click=|^SelectRecord(this)| />
                        </lane>
                    </scrollable>
                </frame>
                <lane *if={IsEmpty}
                      layout="stretch stretch"
                      orientation="vertical"
                      horizontal-content-alignment="middle"
                      vertical-content-alignment="middle">
                    <label color="#5a3a1a"
                           layout="stretch content"
                           horizontal-alignment="middle"
                           text={EmptyMessage} />
                </lane>
            </lane>
            <lane orientation="vertical" layout="330px stretch">
                <lane orientation="horizontal" vertical-content-alignment="middle" margin="0, 0, 0, 4">
                    <image sprite={@Mods/StardewGenetics.Base/Sprites/codex:protected} layout="28px 28px" margin="0, 0, 6, 0" />
                    <label font="dialogue" color="#4a2c10" layout="stretch content" text={DetailHeader} />
                </lane>
                <scrollable layout="stretch stretch" peeking="128">
                    <lane orientation="vertical" layout="stretch content">
                        <frame layout="stretch content"
                               padding="8"
                               background={@Mods/StardewUI/Sprites/ControlBorder}>
                            <lane orientation="vertical" layout="stretch content">
                                <label font="dialogue" color="#6b3f19" layout="stretch content" text={SelectedTitle} />
                                <label color="#7a4a21" layout="stretch content" text={SelectedSubtitle} />
                                <lane orientation="horizontal" margin="0, 2, 0, 2">
                                    <label color="#6b3f19" scale="0.8" margin="0, 0, 8, 0" text={SelectedStatusLabel} />
                                    <label color="#6b3f19" scale="0.8" margin="0, 0, 8, 0" text={SelectedProtectionLabel} />
                                    <label color="#6b3f19" scale="0.8" text={SelectedFavoriteLabel} />
                                </lane>
                                <label color="#5a3a1a" scale="0.78" layout="stretch content" text={SelectedGenotypeLine} />
                                <label color="#5a3a1a" scale="0.78" layout="stretch content" text={SelectedPloidyLine} />
                                <label color="#7a4a21" scale="0.78" layout="stretch content" text={SelectedNote} />
                                <lane orientation="horizontal" margin="0, 4, 0, 2">
                                    <button layout="stretch content"
                                            margin="0, 0, 4, 0"
                                            padding="6, 2"
                                            text={WithdrawStackLabel}
                                            click=|^WithdrawStackSelected()| />
                                    <button layout="stretch content"
                                            padding="6, 2"
                                            text={WithdrawOneLabel}
                                            click=|^WithdrawOneSelected()| />
                                </lane>
                                <lane orientation="horizontal" vertical-content-alignment="middle" margin="0, 0, 0, 4">
                                    <textinput text={<>WithdrawQuantityText}
                                               background={@Mods/StardewUI/Sprites/ControlBorder}
                                               layout="72px 36px"
                                               focusable="true" />
                                    <button layout="stretch content"
                                            margin="4, 0, 0, 0"
                                            padding="6, 2"
                                            text={WithdrawQuantityLabel}
                                            click=|^WithdrawQuantitySelected()| />
                                </lane>
                                <lane orientation="horizontal" margin="0, 0, 0, 4">
                                    <button layout="stretch content"
                                            margin="0, 0, 4, 0"
                                            padding="6, 2"
                                            text={FavoriteToggleLabel}
                                            click=|^ToggleFavoriteSelected()| />
                                    <button layout="stretch content"
                                            padding="6, 2"
                                            text={ProtectLabel}
                                            click=|^ToggleProtectionSelected()| />
                                </lane>
                                <lane orientation="horizontal" margin="0, 0, 0, 4">
                                    <button layout="stretch content"
                                            margin="0, 0, 4, 0"
                                            padding="6, 2"
                                            text={CompareToggleLabel}
                                            click=|^ToggleCompareSelected()| />
                                    <button layout="stretch content"
                                            padding="6, 2"
                                            text={BatchToggleLabel}
                                            click=|^ToggleBatchSelected()| />
                                </lane>
                                <lane *repeat={SelectedSections}
                                      orientation="vertical"
                                      layout="stretch content"
                                      margin="0, 0, 0, 8">
                                    <label font="dialogue"
                                           color="#6b3f19"
                                           layout="stretch content"
                                           text={Header} />
                                    <lane *repeat={Rows}
                                          orientation="vertical"
                                          layout="stretch content"
                                          margin="10, 0, 0, 3">
                                        <label color="#7a4a21"
                                               layout="stretch content"
                                               text={Label} />
                                        <label margin="6, 0, 0, 0"
                                               color="#4a2c10"
                                               layout="stretch content"
                                               text={Value} />
                                    </lane>
                                </lane>
                            </lane>
                        </frame>
                        <label font="dialogue" color="#4a2c10" margin="0, 6, 0, 2" text={CompareHeader} />
                        <frame *if={HasComparison}
                               layout="stretch 110px"
                               padding="6"
                               background={@Mods/StardewUI/Sprites/ControlBorder}>
                            <scrollable layout="stretch stretch" peeking="64">
                                <lane orientation="vertical" layout="stretch content">
                                    <lane *repeat={ComparisonRows}
                                          orientation="vertical"
                                          layout="stretch content"
                                          margin="0, 0, 0, 3">
                                        <label color="#6b3f19" scale="0.78" layout="stretch content" text={Label} />
                                        <label color="#4a2c10" scale="0.75" layout="stretch content" text={ValuesText} />
                                    </lane>
                                </lane>
                            </scrollable>
                        </frame>
                        <button layout="stretch content"
                                margin="0, 4, 0, 4"
                                padding="6, 3"
                                text={CompareClearLabel}
                                click=|^ClearComparison()| />
                        <lane orientation="horizontal" vertical-content-alignment="middle" margin="0, 0, 0, 4">
                            <image sprite={@Mods/StardewGenetics.Base/Sprites/codex:merge} layout="24px 24px" margin="0, 0, 4, 0" />
                            <button layout="stretch content"
                                    padding="6, 2"
                                    text={MergeAllLabel}
                                    click=|^MergeOneClick()| />
                        </lane>
                        <button layout="stretch content"
                                margin="0, 0, 0, 4"
                                padding="6, 2"
                                text={WithdrawBatchLabel}
                                click=|^WithdrawBatchSelected()| />
                        <frame *if={HasPendingConfirmation}
                               layout="stretch content"
                               padding="8"
                               margin="0, 0, 0, 4"
                               background={@Mods/StardewUI/Sprites/ControlBorder}>
                            <lane orientation="vertical" layout="stretch content">
                                <lane orientation="horizontal" vertical-content-alignment="middle" margin="0, 0, 0, 2">
                                    <image sprite={@Mods/StardewGenetics.Base/Sprites/codex:protected} layout="24px 24px" margin="0, 0, 4, 0" />
                                    <label color="#6b3f19" layout="stretch content" text={PendingConfirmationText} />
                                </lane>
                                <lane orientation="horizontal" margin="0, 4, 0, 0">
                                    <button layout="stretch content"
                                            margin="0, 0, 4, 0"
                                            padding="8, 3"
                                            text={ConfirmLabel}
                                            click=|^ConfirmPending()| />
                                    <button layout="stretch content"
                                            padding="8, 3"
                                            text={CancelLabel}
                                            click=|^CancelPending()| />
                                </lane>
                            </lane>
                        </frame>
                        <label *if={IsReadOnly}
                               color="#7a4a21"
                               scale="0.78"
                               layout="stretch content"
                               text={ReadOnlyReason} />
                        <label color="#5a3a1a"
                               scale="0.78"
                               layout="stretch content"
                               text={SourceStatusText} />
                        <label *if={HasStatus}
                               color="#4a2c10"
                               scale="0.78"
                               layout="stretch content"
                               margin="0, 3, 0, 0"
                               text={StatusMessage} />
                        <label color="#7a4a21"
                               scale="0.72"
                               layout="stretch content"
                               margin="0, 4, 0, 0"
                               text={HelpText} />
                    </lane>
                </scrollable>
            </lane>
        </lane>
    </frame>
</lane>
