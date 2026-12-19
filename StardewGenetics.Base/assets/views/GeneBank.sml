<frame layout="96%[720..1440] 88%[360..900]"
       padding="12"
       background={@Mods/StardewUI/Sprites/ControlBorder}>
    <lane orientation="vertical" layout="stretch stretch" horizontal-content-alignment="middle">
        <banner background={@Mods/StardewUI/Sprites/BannerBackground}
                background-border-thickness="48, 0"
                padding="8"
                text={Title} />
        <label margin="0, 4, 0, 0"
               color="#4a2c10"
               scale="0.88"
               text={Subtitle}
               horizontal-alignment="middle" />
        <lane orientation="horizontal"
              layout="stretch stretch"
              margin="0, 8, 0, 0">
            <lane orientation="vertical"
                  layout="14%[112..180] stretch"
                  margin="0, 0, 8, 0">
                <lane orientation="horizontal"
                      vertical-content-alignment="middle"
                      layout="100% content"
                      margin="0, 0, 0, 4">
                    <image sprite={@Mods/StardewGenetics.Base/Sprites/codex:bank} layout="26px 26px" margin="0, 0, 6, 0" />
                    <label font="dialogue" color="#4a2c10" layout="stretch content" text={ViewsHeader} />
                </lane>
                <scrollable layout="stretch stretch" peeking="96" scrollbar-margin="-48, 0, 0, 0">
                    <lane orientation="vertical" layout="stretch content" padding="0, 0, 48, 0">
                        <button *repeat={Views}
                                layout="100% content"
                                margin="0, 0, 0, 3"
                                padding="8, 4"
                                text={DisplayName}
                                opacity={Opacity}
                                click=|^SelectView(this)| />
                        <button layout="100% content"
                                margin="0, 3, 0, 6"
                                padding="8, 4"
                                text={ClearFiltersLabel}
                                click=|^ClearFilters()| />
                        <label font="dialogue" color="#4a2c10" layout="100% content" text={FiltersHeader} />
                        <label margin="0, 4, 0, 2" font="dialogue" color="#6b3f19" layout="100% content" text={GroupModeHeader} />
                        <button *repeat={GroupModes}
                                layout="100% content"
                                margin="0, 0, 0, 2"
                                padding="8, 3"
                                text={DisplayName}
                                opacity={Opacity}
                                click=|^SelectGroupMode(this)| />
                        <label margin="0, 4, 0, 2" font="dialogue" color="#6b3f19" layout="100% content" text={SortHeader} />
                        <button *repeat={SortModes}
                                layout="100% content"
                                margin="0, 0, 0, 2"
                                padding="8, 3"
                                text={DisplayName}
                                opacity={Opacity}
                                click=|^SelectSort(this)| />
                        <lane *if={HasSpeciesFilter} orientation="vertical" layout="100% content">
                            <label margin="0, 6, 0, 2" font="dialogue" color="#6b3f19" layout="100% content" text={SpeciesHeader} />
                            <button *repeat={SpeciesFilters}
                                    layout="100% content"
                                    margin="0, 0, 0, 2"
                                    padding="8, 3"
                                    text={DisplayName}
                                    opacity={Opacity}
                                    click=|^SelectSpecies(this)| />
                        </lane>
                        <lane *if={HasGroupFilter} orientation="vertical" layout="100% content">
                            <label margin="0, 4, 0, 2" font="dialogue" color="#6b3f19" layout="100% content" text={GroupHeader} />
                            <button *repeat={GroupFilters}
                                    layout="100% content"
                                    margin="0, 0, 0, 2"
                                    padding="8, 3"
                                    text={DisplayName}
                                    opacity={Opacity}
                                    click=|^SelectGroup(this)| />
                        </lane>
                        <lane *if={HasQualityFilter} orientation="vertical" layout="100% content">
                            <label margin="0, 4, 0, 2" font="dialogue" color="#6b3f19" layout="100% content" text={QualityHeader} />
                            <button *repeat={QualityFilters}
                                    layout="100% content"
                                    margin="0, 0, 0, 2"
                                    padding="8, 3"
                                    text={DisplayName}
                                    opacity={Opacity}
                                    click=|^SelectQuality(this)| />
                        </lane>
                        <lane *if={HasPloidyFilter} orientation="vertical" layout="100% content">
                            <label margin="0, 4, 0, 2" font="dialogue" color="#6b3f19" layout="100% content" text={PloidyHeader} />
                            <button *repeat={PloidyFilters}
                                    layout="100% content"
                                    margin="0, 0, 0, 2"
                                    padding="8, 3"
                                    text={DisplayName}
                                    opacity={Opacity}
                                    click=|^SelectPloidy(this)| />
                        </lane>
                        <lane *if={HasLineageFilter} orientation="vertical" layout="100% content">
                            <label margin="0, 4, 0, 2" font="dialogue" color="#6b3f19" layout="100% content" text={LineageHeader} />
                            <button *repeat={LineageFilters}
                                    layout="100% content"
                                    margin="0, 0, 0, 2"
                                    padding="8, 3"
                                    text={DisplayName}
                                    opacity={Opacity}
                                    click=|^SelectLineage(this)| />
                        </lane>
                        <lane *if={HasGenerationFilter} orientation="vertical" layout="100% content">
                            <label margin="0, 4, 0, 2" font="dialogue" color="#6b3f19" layout="100% content" text={GenerationHeader} />
                            <button *repeat={GenerationFilters}
                                    layout="100% content"
                                    margin="0, 0, 0, 2"
                                    padding="8, 3"
                                    text={DisplayName}
                                    opacity={Opacity}
                                    click=|^SelectGeneration(this)| />
                        </lane>
                        <lane *if={HasTraitFilter} orientation="vertical" layout="100% content">
                            <label margin="0, 4, 0, 2" font="dialogue" color="#6b3f19" layout="100% content" text={TraitHeader} />
                            <button *repeat={TraitFilters}
                                    layout="100% content"
                                    margin="0, 0, 0, 2"
                                    padding="8, 3"
                                    text={DisplayName}
                                    opacity={Opacity}
                                    click=|^SelectTrait(this)| />
                        </lane>
                        <lane *if={HasUseFilter} orientation="vertical" layout="100% content">
                            <label margin="0, 6, 0, 2" font="dialogue" color="#6b3f19" layout="100% content" text={UseFilterHeader} />
                            <button *repeat={UseFilters}
                                    layout="100% content"
                                    margin="0, 0, 0, 2"
                                    padding="8, 3"
                                    text={DisplayName}
                                    opacity={Opacity}
                                    click=|^SelectUse(this)| />
                            <label margin="0, 4, 0, 2" font="dialogue" color="#6b3f19" layout="100% content" text={MinGradeHeader} />
                            <button *repeat={MinGradeFilters}
                                    layout="100% content"
                                    margin="0, 0, 0, 2"
                                    padding="8, 3"
                                    text={DisplayName}
                                    opacity={Opacity}
                                    click=|^SelectMinGrade(this)| />
                            <label margin="0, 4, 0, 2" font="dialogue" color="#6b3f19" layout="100% content" text={EvaluationStatusHeader} />
                            <button *repeat={EvaluationStatusFilters}
                                    layout="100% content"
                                    margin="0, 0, 0, 2"
                                    padding="8, 3"
                                    text={DisplayName}
                                    opacity={Opacity}
                                    click=|^SelectEvaluationStatus(this)| />
                            <label margin="0, 4, 0, 2" font="dialogue" color="#6b3f19" layout="100% content" text={UseSortHeader} />
                            <button *repeat={UseSortOptions}
                                    layout="100% content"
                                    margin="0, 0, 0, 2"
                                    padding="8, 3"
                                    text={DisplayName}
                                    opacity={Opacity}
                                    click=|^SelectUseSort(this)| />
                        </lane>
                    </lane>
                </scrollable>
            </lane>
            <lane orientation="vertical"
                  layout="21%[160..240] stretch"
                  margin="0, 0, 8, 0">
                <lane orientation="horizontal"
                      vertical-content-alignment="middle"
                      layout="100% content"
                      margin="0, 0, 0, 4">
                    <image sprite={@Mods/StardewGenetics.Base/Sprites/codex:notebook} layout="26px 26px" margin="0, 0, 6, 0" />
                    <label font="dialogue" color="#4a2c10" layout="stretch content" text={InventoryHeader} />
                </lane>
                <button layout="100% content"
                        margin="0, 0, 0, 6"
                        padding="6, 4"
                        text={DepositAllLabel}
                        click=|^DepositAll()| />
                <frame layout="stretch stretch"
                       padding="6, 6, 56, 12"
                       background={@Mods/StardewUI/Sprites/ControlBorder}>
                    <scrollable layout="stretch stretch" peeking="96" scrollbar-margin="4, 0, 0, 0">
                        <lane orientation="vertical" layout="stretch content">
                            <lane *if={IsInventoryEmpty}
                                  orientation="vertical"
                                  layout="100% content"
                                  margin="0, 4, 0, 0">
                                <label color="#5a3a1a"
                                       layout="100% content"
                                       text={InventoryEmptyMessage} />
                            </lane>
                            <frame *repeat={InventoryItems}
                                   layout="100% content"
                                   margin="0, 0, 0, 4"
                                   padding="6"
                                   background={@Mods/StardewUI/Sprites/ControlBorder}
                                   opacity={Opacity}>
                                <lane orientation="vertical" layout="100% content">
                                    <label color="#4a2c10" layout="100% content" text={DisplayLine} />
                                    <label color="#7a4a21" scale="0.75" layout="100% content" text={StatusLabel} />
                                    <button *if={CanDeposit}
                                            layout="100% content"
                                            margin="0, 3, 0, 0"
                                            padding="6, 2"
                                            text={DepositStackLabel}
                                            click=|^DepositStack(this)| />
                                    <button *if={CanDeposit}
                                            layout="100% content"
                                            margin="0, 2, 0, 0"
                                            padding="6, 2"
                                            text={DepositOneLabel}
                                            click=|^DepositOne(this)| />
                                </lane>
                            </frame>
                        </lane>
                    </scrollable>
                </frame>
            </lane>
            <lane orientation="vertical"
                  layout="40%[260..560] stretch"
                  margin="0, 0, 8, 0">
                <textinput text={<>SearchText}
                           placeholder={SearchPlaceholder}
                           background={@Mods/StardewUI/Sprites/ControlBorder}
                           layout="100% 42px"
                           focusable="true" />
                <label color="#5a3a1a"
                       scale="0.8"
                       margin="0, 4, 0, 2"
                       layout="100% content"
                       text={EntriesHeader} />
                <lane orientation="horizontal"
                      vertical-content-alignment="middle"
                      layout="100% content"
                      margin="0, 0, 0, 2">
                    <button layout="content content"
                            padding="6, 2"
                            text={PreviousPageLabel}
                            click=|^PreviousPage()| />
                    <button layout="content content"
                            margin="4, 0, 0, 0"
                            padding="6, 2"
                            text={NextPageLabel}
                            click=|^NextPage()| />
                </lane>
                <label color="#5a3a1a"
                       scale="0.8"
                       margin="0, 0, 0, 4"
                       layout="100% content"
                       text={PageInfo} />
                <lane orientation="horizontal"
                      vertical-content-alignment="middle"
                      layout="100% content"
                      margin="0, 2, 0, 4">
                    <image sprite={@Mods/StardewGenetics.Base/Sprites/codex:bank} layout="24px 24px" margin="0, 0, 6, 0" />
                    <label font="dialogue" color="#4a2c10" layout="stretch content" text={BankHeader} />
                </lane>
                <frame layout="stretch stretch"
                       padding="6, 6, 56, 12"
                       background={@Mods/StardewUI/Sprites/ControlBorder}>
                    <scrollable layout="stretch stretch" peeking="128" scrollbar-margin="4, 0, 0, 0">
                        <lane orientation="vertical" layout="stretch content">
                            <button *repeat={Entries}
                                    layout="100% content"
                                    margin="0, 0, 0, 4"
                                    padding="8, 4"
                                    text={DisplayLine}
                                    click=|^SelectRecord(this)| />
                            <lane *if={IsEmpty}
                                  orientation="vertical"
                                  layout="100% content"
                                  margin="4, 2, 0, 0">
                                <label color="#5a3a1a"
                                       layout="100% content"
                                       text={EmptyMessage} />
                            </lane>
                        </lane>
                    </scrollable>
                </frame>
            </lane>
            <lane orientation="vertical" layout="stretch stretch">
                <lane orientation="horizontal"
                      vertical-content-alignment="middle"
                      layout="100% content"
                      margin="0, 0, 0, 4">
                    <image sprite={@Mods/StardewGenetics.Base/Sprites/codex:protected} layout="26px 26px" margin="0, 0, 6, 0" />
                    <label font="dialogue" color="#4a2c10" layout="stretch content" text={DetailHeader} />
                </lane>
                <scrollable layout="stretch stretch" peeking="96" scrollbar-margin="-48, 0, 0, 0">
                    <lane orientation="vertical" layout="stretch content" padding="0, 0, 48, 0">
                        <frame layout="100% content"
                               padding="8"
                               background={@Mods/StardewUI/Sprites/ControlBorder}>
                            <lane orientation="vertical" layout="100% content">
                                <label font="dialogue" color="#6b3f19" layout="100% content" text={SelectedTitle} />
                                <label *if={HasSelection} color="#7a4a21" layout="100% content" text={SelectedSubtitle} />
                                <lane *if={HasSelection} orientation="vertical" layout="100% content" margin="0, 2, 0, 2">
                                    <label color="#6b3f19" scale="0.8" layout="100% content" text={SelectedStatusLabel} />
                                    <label color="#6b3f19" scale="0.8" layout="100% content" text={SelectedProtectionLabel} />
                                    <label color="#6b3f19" scale="0.8" layout="100% content" text={SelectedFavoriteLabel} />
                                </lane>
                                <label *if={HasSelection} color="#5a3a1a" scale="0.78" layout="100% content" text={SelectedGenotypeLine} />
                                <label *if={HasSelection} color="#5a3a1a" scale="0.78" layout="100% content" text={SelectedPloidyLine} />
                                <label *if={HasSelection} color="#7a4a21" scale="0.78" layout="100% content" text={SelectedNote} />
                                <lane *if={HasSelection} orientation="vertical" layout="100% content" margin="0, 4, 0, 2">
                                    <button layout="100% content"
                                            margin="0, 0, 0, 4"
                                            padding="6, 2"
                                            text={WithdrawStackLabel}
                                            click=|^WithdrawStackSelected()| />
                                    <button layout="100% content"
                                            margin="0, 0, 0, 4"
                                            padding="6, 2"
                                            text={WithdrawOneLabel}
                                            click=|^WithdrawOneSelected()| />
                                    <lane orientation="horizontal" vertical-content-alignment="middle" layout="100% content" margin="0, 0, 0, 4">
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
                                    <button layout="100% content"
                                            margin="0, 0, 0, 4"
                                            padding="6, 2"
                                            text={FavoriteToggleLabel}
                                            click=|^ToggleFavoriteSelected()| />
                                    <button layout="100% content"
                                            margin="0, 0, 0, 4"
                                            padding="6, 2"
                                            text={ProtectLabel}
                                            click=|^ToggleProtectionSelected()| />
                                    <button layout="100% content"
                                            margin="0, 0, 0, 4"
                                            padding="6, 2"
                                            text={CompareToggleLabel}
                                            click=|^ToggleCompareSelected()| />
                                    <button layout="100% content"
                                            margin="0, 0, 0, 4"
                                            padding="6, 2"
                                            text={BatchToggleLabel}
                                            click=|^ToggleBatchSelected()| />
                                </lane>
                                <lane *repeat={SelectedSections}
                                      orientation="vertical"
                                      layout="100% content"
                                      margin="0, 0, 0, 8">
                                    <label font="dialogue"
                                           color="#6b3f19"
                                           layout="100% content"
                                           text={Header} />
                                    <lane *repeat={Rows}
                                          orientation="vertical"
                                          layout="100% content"
                                          margin="10, 0, 0, 3">
                                        <label color="#7a4a21"
                                               layout="100% content"
                                               text={Label} />
                                        <label margin="6, 0, 0, 0"
                                               color="#4a2c10"
                                               layout="100% content"
                                               text={Value} />
                                    </lane>
                                </lane>
                            </lane>
                        </frame>
                        <label *if={HasComparison} font="dialogue" color="#4a2c10" layout="100% content" margin="0, 6, 0, 2" text={CompareHeader} />
                        <frame *if={HasComparison}
                               layout="100% 128px"
                               padding="6, 6, 56, 10"
                               background={@Mods/StardewUI/Sprites/ControlBorder}>
                            <scrollable layout="stretch stretch" peeking="64" scrollbar-margin="4, 0, 0, 0">
                                <lane orientation="vertical" layout="stretch content">
                                    <lane *repeat={ComparisonRows}
                                          orientation="vertical"
                                          layout="100% content"
                                          margin="0, 0, 0, 3">
                                        <label color="#6b3f19" scale="0.78" layout="100% content" text={Label} />
                                        <label color="#4a2c10" scale="0.75" layout="100% content" text={ValuesText} />
                                    </lane>
                                </lane>
                            </scrollable>
                        </frame>
                        <button *if={HasComparison}
                                layout="100% content"
                                margin="0, 4, 0, 4"
                                padding="6, 3"
                                text={CompareClearLabel}
                                click=|^ClearComparison()| />
                        <lane *if={HasEntries} orientation="vertical" layout="100% content" margin="0, 4, 0, 4">
                            <lane orientation="horizontal" vertical-content-alignment="middle" layout="100% content" margin="0, 0, 0, 4">
                                <image sprite={@Mods/StardewGenetics.Base/Sprites/codex:merge} layout="24px 24px" margin="0, 0, 4, 0" />
                                <button layout="stretch content"
                                        padding="6, 2"
                                        text={MergeAllLabel}
                                        click=|^MergeOneClick()| />
                            </lane>
                            <button *if={HasBatchSelection}
                                    layout="100% content"
                                    margin="0, 0, 0, 4"
                                    padding="6, 2"
                                    text={WithdrawBatchLabel}
                                    click=|^WithdrawBatchSelected()| />
                        </lane>
                        <frame *if={HasPendingConfirmation}
                               layout="100% content"
                               padding="8"
                               margin="0, 0, 0, 4"
                               background={@Mods/StardewUI/Sprites/ControlBorder}>
                            <lane orientation="vertical" layout="100% content">
                                <lane orientation="horizontal" vertical-content-alignment="middle" layout="100% content" margin="0, 0, 0, 2">
                                    <image sprite={@Mods/StardewGenetics.Base/Sprites/codex:protected} layout="24px 24px" margin="0, 0, 4, 0" />
                                    <label color="#6b3f19" layout="stretch content" text={PendingConfirmationText} />
                                </lane>
                                <lane orientation="vertical" layout="100% content" margin="0, 4, 0, 0">
                                    <button layout="100% content"
                                            margin="0, 0, 0, 4"
                                            padding="8, 3"
                                            text={ConfirmLabel}
                                            click=|^ConfirmPending()| />
                                    <button layout="100% content"
                                            padding="8, 3"
                                            text={CancelLabel}
                                            click=|^CancelPending()| />
                                </lane>
                            </lane>
                        </frame>
                        <label *if={IsReadOnly}
                               color="#7a4a21"
                               scale="0.78"
                               layout="100% content"
                               text={ReadOnlyReason} />
                        <label color="#5a3a1a"
                               scale="0.78"
                               layout="100% content"
                               text={SourceStatusText} />
                        <label *if={HasStatus}
                               color="#4a2c10"
                               scale="0.78"
                               layout="100% content"
                               margin="0, 3, 0, 0"
                               text={StatusMessage} />
                        <label color="#7a4a21"
                               scale="0.72"
                               layout="100% content"
                               margin="0, 4, 0, 0"
                               text={HelpText} />
                    </lane>
                </scrollable>
            </lane>
        </lane>
    </lane>
</frame>
