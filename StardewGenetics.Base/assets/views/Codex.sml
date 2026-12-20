<frame layout="96%[560..1280] 88%[300..900]"
       padding="14"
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
        <lane *if={IsCodexPage} orientation="horizontal" layout="stretch stretch" margin="0, 10, 0, 0">
            <lane orientation="vertical" layout="20%[140..220] stretch" margin="0, 0, 12, 0">
                <scrollable layout="stretch stretch" peeking="64" scrollbar-margin="-48, 0, 0, 0">
                    <lane orientation="vertical" layout="stretch content" padding="0, 0, 48, 0">
                        <lane orientation="horizontal" vertical-content-alignment="middle" layout="100% content" margin="0, 0, 0, 6">
                            <image sprite={@Mods/StardewGenetics.Base/Sprites/codex:leaf} layout="32px 32px" margin="0, 0, 8, 0" />
                            <label font="dialogue" color="#4a2c10" layout="stretch content" text={CategoriesHeader} />
                        </lane>
                        <button *repeat={Categories}
                                layout="100% content"
                                margin="0, 0, 0, 4"
                                padding="8, 4"
                                text={DisplayName}
                                opacity={Opacity}
                                click=|^SelectCategory(this)| />
                        <label margin="0, 10, 0, 4"
                               font="dialogue"
                               color="#4a2c10"
                               layout="100% content"
                               text={LevelsHeader} />
                        <button *repeat={LevelFilters}
                                layout="100% content"
                                margin="0, 0, 0, 4"
                                padding="8, 4"
                                text={DisplayName}
                                opacity={Opacity}
                                click=|^SelectLevel(this)| />
                        <lane *if={HasUseFilter} orientation="vertical" layout="100% content">
                            <label margin="0, 10, 0, 4"
                                   font="dialogue"
                                   color="#4a2c10"
                                   layout="100% content"
                                   text={UseFilterHeader} />
                            <button *repeat={UseFilters}
                                    layout="100% content"
                                    margin="0, 0, 0, 3"
                                    padding="8, 4"
                                    text={DisplayName}
                                    opacity={Opacity}
                                    click=|^SelectUse(this)| />
                            <label margin="0, 6, 0, 3"
                                   font="dialogue"
                                   color="#4a2c10"
                                   layout="100% content"
                                   text={MinGradeHeader} />
                            <button *repeat={MinGradeFilters}
                                    layout="100% content"
                                    margin="0, 0, 0, 3"
                                    padding="8, 4"
                                    text={DisplayName}
                                    opacity={Opacity}
                                    click=|^SelectMinGrade(this)| />
                            <label margin="0, 6, 0, 3"
                                   font="dialogue"
                                   color="#4a2c10"
                                   layout="100% content"
                                   text={EvaluationStatusHeader} />
                            <button *repeat={EvaluationStatusFilters}
                                    layout="100% content"
                                    margin="0, 0, 0, 3"
                                    padding="8, 4"
                                    text={DisplayName}
                                    opacity={Opacity}
                                    click=|^SelectEvaluationStatus(this)| />
                            <label margin="0, 6, 0, 3"
                                   font="dialogue"
                                   color="#4a2c10"
                                   layout="100% content"
                                   text={UseSortHeader} />
                            <button *repeat={UseSortOptions}
                                    layout="100% content"
                                    margin="0, 0, 0, 3"
                                    padding="8, 4"
                                    text={DisplayName}
                                    opacity={Opacity}
                                    click=|^SelectUseSort(this)| />
                        </lane>
                        <lane orientation="horizontal" vertical-content-alignment="middle" layout="100% content" margin="0, 12, 0, 4">
                            <image sprite={@Mods/StardewGenetics.Base/Sprites/codex:notebook} layout="28px 28px" margin="0, 0, 6, 0" />
                            <label font="dialogue" color="#4a2c10" layout="stretch content" text={HelpTitle} />
                        </lane>
                        <label color="#5a3a1a" scale="0.78" layout="100% content" margin="0, 0, 0, 4" text={HelpLine1} />
                        <label color="#5a3a1a" scale="0.78" layout="100% content" margin="0, 0, 0, 4" text={HelpLine2} />
                        <label color="#5a3a1a" scale="0.78" layout="100% content" margin="0, 0, 0, 4" text={HelpLine3} />
                        <label color="#5a3a1a" scale="0.78" layout="100% content" margin="0, 0, 0, 4" text={HelpLine4} />
                        <lane orientation="horizontal" vertical-content-alignment="middle" layout="100% content" margin="0, 10, 0, 4">
                            <image sprite={@Mods/StardewGenetics.Base/Sprites/codex:notebook} layout="28px 28px" margin="0, 0, 6, 0" />
                            <label font="dialogue" color="#4a2c10" layout="stretch content" text={ResearchOverviewTitle} />
                        </lane>
                        <label color="#7a4a21" scale="0.74" layout="100% content" margin="0, 0, 0, 6" text={ResearchOverviewSettlement} />
                        <lane *repeat={ResearchOverviewGroups}
                              orientation="vertical"
                              layout="100% content"
                              margin="0, 0, 0, 8">
                            <label font="dialogue" color="#6b3f19" scale="0.86" layout="100% content" text={Title} />
                            <label *repeat={Lines}
                                   color="#4a2c10"
                                   scale="0.74"
                                   layout="100% content"
                                   margin="6, 0, 0, 2"
                                   text={Text} />
                        </lane>
                    </lane>
                </scrollable>
                <lane orientation="vertical" layout="100% content" margin="0, 8, 0, 0">
                    <button *if={CanOpenGeneBank}
                            layout="stretch content"
                            margin="0, 0, 0, 4"
                            padding="8, 4"
                            text={GeneBankEntryLabel}
                            click=|^OpenGeneBank()| />
                    <button *if={HasVarietyPage}
                            layout="stretch content"
                            margin="0, 0, 0, 4"
                            padding="8, 4"
                            text={VarietyPageEntryLabel}
                            click=|^OpenVarietiesPage()| />
                    <button *if={HasNpcPreferencePage}
                            layout="stretch content"
                            margin="0, 0, 0, 4"
                            padding="8, 4"
                            text={NpcPreferenceEntryLabel}
                            click=|^OpenNpcPreferencePage()| />
                    <label color="#5a3a1a"
                           scale="0.75"
                           layout="100% content"
                           text={KeyHelpText} />
                </lane>
            </lane>
            <lane orientation="vertical" layout="40%[210..320] stretch" margin="0, 0, 12, 0">
                <lane orientation="horizontal" vertical-content-alignment="middle" layout="100% content" margin="0, 0, 0, 6">
                    <image sprite={@Mods/StardewGenetics.Base/Sprites/codex:sprout} layout="32px 32px" margin="0, 0, 8, 0" />
                    <textinput text={<>SearchText}
                               placeholder={SearchPlaceholder}
                               background={@Mods/StardewUI/Sprites/ControlBorder}
                               layout="stretch 44px"
                               focusable="true" />
                </lane>
                <label color="#5a3a1a"
                       scale="0.8"
                       margin="0, 0, 0, 4"
                       layout="100% content"
                       text={EntriesHeader} />
                <frame *if={HasEntries}
                       layout="stretch stretch"
                       padding="8, 8, 56, 12"
                       background={@Mods/StardewUI/Sprites/ControlBorder}>
                    <scrollable layout="stretch stretch" peeking="128" scrollbar-margin="4, 0, 0, 0">
                        <lane orientation="vertical" layout="stretch content">
                            <button *repeat={Entries}
                                    layout="100% content"
                                    margin="0, 0, 0, 4"
                                    padding="8, 4"
                                    text={DisplayLine}
                                    click=|^SelectEntry(this)| />
                        </lane>
                    </scrollable>
                </frame>
                <lane *if={IsEmpty}
                      layout="stretch stretch"
                      orientation="vertical"
                      horizontal-content-alignment="middle"
                      vertical-content-alignment="middle">
                    <label color="#5a3a1a"
                           layout="100% content"
                           horizontal-alignment="middle"
                           text={EmptyMessage} />
                </lane>
            </lane>
            <frame layout="stretch stretch"
                   padding="12"
                   background={@Mods/StardewUI/Sprites/ControlBorder}>
                <lane orientation="vertical" layout="stretch stretch">
                    <lane orientation="horizontal" vertical-content-alignment="middle" layout="100% content" margin="0, 0, 0, 4">
                        <image sprite={@Mods/StardewGenetics.Base/Sprites/codex:sprout} layout="32px 32px" margin="0, 0, 8, 0" />
                        <label font="dialogue" color="#4a2c10" layout="stretch content" text={DetailHeader} />
                    </lane>
                    <lane orientation="horizontal" vertical-content-alignment="middle" layout="100% content" margin="0, 0, 0, 4">
                        <label font="dialogue" color="#6b3f19" layout="stretch content" text={SelectedEntryTitle} />
                        <label color="#7a4a21" margin="6, 0, 0, 0" text={SelectedEntryKindLabel} />
                        <label color="#7a4a21" margin="6, 0, 0, 0" text={SelectedEntryStatusLabel} />
                    </lane>
                    <label color="#5a3a1a"
                           layout="100% content"
                           margin="0, 0, 0, 8"
                           text={SelectedEntrySubtitle} />
                    <frame layout="stretch stretch"
                           padding="8, 8, 56, 12"
                           background={@Mods/StardewUI/Sprites/ControlBorder}>
                        <scrollable layout="stretch stretch" peeking="128" scrollbar-margin="4, 0, 0, 0">
                            <lane orientation="vertical" layout="stretch content">
                                <lane *repeat={SelectedSections}
                                      orientation="vertical"
                                      layout="100% content"
                                      margin="0, 0, 0, 10">
                                    <label font="dialogue"
                                           color="#6b3f19"
                                           layout="100% content"
                                           text={Header} />
                                    <lane *repeat={Rows}
                                          orientation="vertical"
                                          layout="100% content"
                                          margin="12, 0, 0, 4">
                                        <label color="#7a4a21"
                                               layout="100% content"
                                               text={Label} />
                                        <label margin="8, 0, 0, 0"
                                               color="#4a2c10"
                                               layout="100% content"
                                               text={Value} />
                                    </lane>
                                </lane>
                            </lane>
                        </scrollable>
                    </frame>
                    <lane orientation="vertical" layout="100% content" margin="0, 8, 0, 0">
                        <lane orientation="horizontal" vertical-content-alignment="middle" layout="100% content">
                            <label font="dialogue" color="#4a2c10" text={DifficultyHeader} />
                            <label color="#6b3f19" margin="8, 0, 0, 0" text={CurrentDifficultyName} />
                        </lane>
                        <label color="#7a4a21"
                               scale="0.78"
                               layout="100% content"
                               text={DifficultyNote} />
                        <label color="#5a3a1a"
                               scale="0.74"
                               layout="100% content"
                               text={SyncStatusText} />
                    </lane>
                </lane>
            </frame>
        </lane>
        <lane *if={IsVarietyPage} orientation="horizontal" layout="stretch stretch" margin="0, 10, 0, 0">
            <lane orientation="vertical" layout="18%[130..200] stretch" margin="0, 0, 10, 0">
                <button layout="100% content"
                        margin="0, 0, 0, 6"
                        padding="8, 4"
                        text={VarietyPageBackLabel}
                        click=|^OpenCodexPage()| />
                <label font="dialogue"
                       color="#4a2c10"
                       layout="100% content"
                       margin="0, 0, 0, 4"
                       text={VarietySpeciesHeader} />
                <scrollable layout="stretch stretch" peeking="64" scrollbar-margin="-48, 0, 0, 0">
                    <lane orientation="vertical" layout="stretch content" padding="0, 0, 48, 0">
                        <button *repeat={VarietySpeciesFilters}
                                layout="100% content"
                                margin="0, 0, 0, 3"
                                padding="8, 4"
                                text={DisplayName}
                                opacity={Opacity}
                                click=|^SelectVarietySpecies(this)| />
                    </lane>
                </scrollable>
            </lane>
            <lane orientation="vertical" layout="36%[190..280] stretch" margin="0, 0, 10, 0">
                <textinput text={<>VarietySearchText}
                           placeholder={VarietySearchPlaceholder}
                           background={@Mods/StardewUI/Sprites/ControlBorder}
                           layout="100% 44px"
                           focusable="true" />
                <label color="#5a3a1a"
                       scale="0.8"
                       margin="0, 4, 0, 4"
                       layout="100% content"
                       text={VarietyEntriesHeader} />
                <frame *if={HasVarietyEntries}
                       layout="stretch stretch"
                       padding="6, 6, 56, 10"
                       background={@Mods/StardewUI/Sprites/ControlBorder}>
                    <scrollable layout="stretch stretch" peeking="64" scrollbar-margin="4, 0, 0, 0">
                        <lane orientation="vertical" layout="stretch content">
                            <button *repeat={VarietyEntries}
                                    layout="100% content"
                                    margin="0, 0, 0, 4"
                                    padding="8, 4"
                                    text={DisplayLine}
                                    click=|^SelectVarietyEntry(this)| />
                        </lane>
                    </scrollable>
                </frame>
                <label *if={IsVarietyEmpty}
                       color="#5a3a1a"
                       layout="100% content"
                       margin="0, 4, 0, 0"
                       text={VarietyEmptyMessage} />
                <frame *if={VarietyCanModify}
                       layout="100% content"
                       margin="0, 8, 0, 0"
                       padding="8"
                       background={@Mods/StardewUI/Sprites/ControlBorder}>
                    <lane orientation="vertical" layout="100% content">
                        <label font="dialogue"
                               color="#6b3f19"
                               layout="100% content"
                               text={VarietyRegisterHeader} />
                        <label color="#5a3a1a"
                               scale="0.78"
                               layout="100% content"
                               text={VarietyCandidatesHeader} />
                        <frame *if={HasVarietyCandidates}
                               layout="100% 112px"
                               padding="4, 4, 56, 8"
                               background={@Mods/StardewUI/Sprites/ControlBorder}>
                            <scrollable layout="stretch stretch" peeking="48" scrollbar-margin="4, 0, 0, 0">
                                <lane orientation="vertical" layout="stretch content">
                                    <button *repeat={VarietyCandidates}
                                            layout="100% content"
                                            margin="0, 0, 0, 2"
                                            padding="6, 2"
                                            text={DisplayName}
                                            opacity={Opacity}
                                            click=|^SelectVarietyCandidate(this)| />
                                </lane>
                            </scrollable>
                        </frame>
                        <label *if={IsVarietyCandidateEmpty}
                               color="#5a3a1a"
                               scale="0.78"
                               layout="100% content"
                               text={VarietyCandidateEmptyMessage} />
                        <label color="#7a4a21"
                               scale="0.78"
                               layout="100% content"
                               margin="0, 2, 0, 2"
                               text={VarietySelectedCandidateLine} />
                        <textinput text={<>VarietyNewName}
                                   placeholder={VarietyNewNamePlaceholder}
                                   background={@Mods/StardewUI/Sprites/ControlBorder}
                                   layout="100% 38px"
                                   focusable="true" />
                        <button layout="100% content"
                                margin="0, 4, 0, 0"
                                padding="8, 3"
                                text={VarietyRegisterLabel}
                                click=|^RegisterSelectedVariety()| />
                        <label *if={HasVarietyRegisterFeedback}
                               color="#4a2c10"
                               scale="0.76"
                               layout="100% content"
                               margin="0, 4, 0, 0"
                               text={VarietyRegisterFeedback} />
                    </lane>
                </frame>
                <label *if={VarietyIsReadOnly}
                       color="#7a4a21"
                       scale="0.78"
                       layout="100% content"
                       margin="0, 6, 0, 0"
                       text={VarietyReadOnlyReason} />
            </lane>
            <frame layout="stretch stretch"
                   padding="10"
                   background={@Mods/StardewUI/Sprites/ControlBorder}>
                <lane orientation="vertical" layout="stretch stretch">
                    <lane orientation="horizontal" vertical-content-alignment="middle" layout="100% content" margin="0, 0, 0, 4">
                        <image sprite={@Mods/StardewGenetics.Base/Sprites/codex:sprout} layout="32px 32px" margin="0, 0, 8, 0" />
                        <label font="dialogue" color="#4a2c10" layout="stretch content" text={VarietyDetailHeader} />
                    </lane>
                    <lane *if={HasVarietySelected} orientation="vertical" layout="100% content">
                        <label font="dialogue"
                               color="#6b3f19"
                               layout="100% content"
                               text={VarietySelectedTitle} />
                        <label color="#7a4a21"
                               layout="100% content"
                               margin="0, 0, 0, 6"
                               text={VarietySelectedSubtitle} />
                    </lane>
                    <frame layout="stretch stretch"
                           padding="8, 8, 56, 12"
                           background={@Mods/StardewUI/Sprites/ControlBorder}>
                        <scrollable layout="stretch stretch" peeking="128" scrollbar-margin="4, 0, 0, 0">
                            <lane orientation="vertical" layout="stretch content">
                                <label *if={HasVarietySelectedNote}
                                       color="#9a2a1a"
                                       scale="0.8"
                                       layout="100% content"
                                       margin="0, 0, 0, 6"
                                       text={VarietySelectedNote} />
                                <lane *repeat={VarietySelectedSections}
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
                        </scrollable>
                    </frame>
                    <lane *if={VarietyCanModify} orientation="vertical" layout="100% content" margin="0, 8, 0, 0">
                        <label color="#6b3f19"
                               scale="0.82"
                               layout="100% content"
                               text={VarietyRenameHeader} />
                        <lane orientation="horizontal" vertical-content-alignment="middle" layout="100% content" margin="0, 2, 0, 4">
                            <textinput text={<>VarietyRenameText}
                                       placeholder={VarietyRenamePlaceholder}
                                       background={@Mods/StardewUI/Sprites/ControlBorder}
                                       layout="stretch 38px"
                                       focusable="true" />
                            <button layout="content content"
                                    margin="4, 0, 0, 0"
                                    padding="8, 3"
                                    text={VarietyRenameLabel}
                                    click=|^RenameSelectedVariety()| />
                        </lane>
                        <button layout="content content"
                                padding="8, 3"
                                text={VarietyUnregisterLabel}
                                click=|^RequestUnregisterVariety()| />
                        <frame *if={VarietyHasPendingUnregister}
                               layout="100% content"
                               padding="8"
                               margin="0, 6, 0, 0"
                               background={@Mods/StardewUI/Sprites/ControlBorder}>
                            <lane orientation="vertical" layout="100% content">
                                <label color="#6b3f19"
                                       layout="100% content"
                                       text={VarietyPendingUnregisterText} />
                                <lane orientation="vertical" layout="100% content" margin="0, 4, 0, 0">
                                    <button layout="content content"
                                            margin="0, 0, 0, 4"
                                            padding="8, 3"
                                            text={VarietyConfirmLabel}
                                            click=|^ConfirmUnregisterVariety()| />
                                    <button layout="content content"
                                            padding="8, 3"
                                            text={VarietyCancelLabel}
                                            click=|^CancelUnregisterVariety()| />
                                </lane>
                            </lane>
                        </frame>
                    </lane>
                    <label *if={HasVarietyOperationFeedback}
                           color="#4a2c10"
                           scale="0.78"
                           layout="100% content"
                           margin="0, 4, 0, 0"
                           text={VarietyOperationFeedback} />
                    <label *if={VarietyIsReadOnly}
                           color="#7a4a21"
                           scale="0.78"
                           layout="100% content"
                           text={VarietyReadOnlyReason} />
                </lane>
            </frame>
        </lane>
        <lane *if={IsNpcPreferencePage} orientation="horizontal" layout="stretch stretch" margin="0, 10, 0, 0">
            <lane orientation="vertical" layout="24%[160..240] stretch" margin="0, 0, 10, 0">
                <button layout="100% content"
                        margin="0, 0, 0, 6"
                        padding="8, 4"
                        text={NpcPreferenceBackLabel}
                        click=|^OpenCodexPage()| />
                <label font="dialogue"
                       color="#4a2c10"
                       layout="100% content"
                       margin="0, 0, 0, 4"
                       text={NpcPreferenceListHeader} />
                <label color="#5a3a1a"
                       scale="0.8"
                       layout="100% content"
                       margin="0, 0, 0, 4"
                       text={NpcPreferenceEntriesHeader} />
                <frame *if={HasNpcPreferenceEntries}
                       layout="stretch stretch"
                       padding="6, 6, 56, 10"
                       background={@Mods/StardewUI/Sprites/ControlBorder}>
                    <scrollable layout="stretch stretch" peeking="64" scrollbar-margin="4, 0, 0, 0">
                        <lane orientation="vertical" layout="stretch content">
                            <button *repeat={NpcPreferenceEntries}
                                    layout="100% content"
                                    margin="0, 0, 0, 4"
                                    padding="8, 4"
                                    text={DisplayLine}
                                    opacity={Opacity}
                                    click=|^SelectNpcPreferenceEntry(this)| />
                        </lane>
                    </scrollable>
                </frame>
                <label *if={IsNpcPreferenceEmpty}
                       color="#5a3a1a"
                       layout="100% content"
                       margin="0, 4, 0, 0"
                       text={NpcPreferenceEmptyMessage} />
            </lane>
            <frame layout="stretch stretch"
                   padding="12"
                   background={@Mods/StardewUI/Sprites/ControlBorder}>
                <lane orientation="vertical" layout="stretch stretch">
                    <lane orientation="horizontal" vertical-content-alignment="middle" layout="100% content" margin="0, 0, 0, 4">
                        <image sprite={@Mods/StardewGenetics.Base/Sprites/codex:sprout} layout="32px 32px" margin="0, 0, 8, 0" />
                        <label font="dialogue" color="#4a2c10" layout="stretch content" text={NpcPreferenceDetailHeader} />
                    </lane>
                    <lane *if={HasSelectedNpcPreference} orientation="vertical" layout="100% content">
                        <label font="dialogue"
                               color="#6b3f19"
                               layout="100% content"
                               text={SelectedNpcPreferenceTitle} />
                        <label color="#7a4a21"
                               layout="100% content"
                               margin="0, 0, 0, 4"
                               text={SelectedNpcPreferenceSubtitle} />
                    </lane>
                    <label *if={HasSelectedNpcPreferenceNote}
                           color="#5a3a1a"
                           layout="100% content"
                           margin="0, 0, 0, 6"
                           text={SelectedNpcPreferenceNote} />
                    <frame layout="stretch stretch"
                           padding="8, 8, 56, 12"
                           background={@Mods/StardewUI/Sprites/ControlBorder}>
                        <scrollable layout="stretch stretch" peeking="128" scrollbar-margin="4, 0, 0, 0">
                            <lane orientation="vertical" layout="stretch content">
                                <lane *repeat={SelectedNpcPreferenceSections}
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
                        </scrollable>
                    </frame>
                </lane>
            </frame>
        </lane>
    </lane>
</frame>
