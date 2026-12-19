<lane orientation="vertical" horizontal-content-alignment="middle">
    <banner background={@Mods/StardewUI/Sprites/BannerBackground}
            background-border-thickness="48, 0"
            padding="12"
            text={Title} />
    <label margin="0, 8, 0, 0"
           color="#4a2c10"
           text={Subtitle}
           horizontal-alignment="middle" />
    <frame layout="90%[960..1280] 84%[560..780]"
           margin="0, 12, 0, 0"
           padding="20"
           background={@Mods/StardewUI/Sprites/ControlBorder}>
        <lane orientation="horizontal" layout="stretch stretch">
            <lane orientation="vertical" layout="236px stretch" margin="0, 0, 12, 0">
                <lane orientation="horizontal" vertical-content-alignment="middle" margin="0, 0, 0, 6">
                    <image sprite={@Mods/StardewGenetics.Base/Sprites/codex:leaf} layout="32px 32px" margin="0, 0, 8, 0" />
                    <label font="dialogue" color="#4a2c10" text={CategoriesHeader} />
                </lane>
                <button *repeat={Categories}
                        layout="stretch content"
                        margin="0, 0, 0, 4"
                        padding="8, 4"
                        text={DisplayName}
                        opacity={Opacity}
                        click=|^SelectCategory(this)| />
                <label margin="0, 10, 0, 4"
                       font="dialogue"
                       color="#4a2c10"
                       text={LevelsHeader} />
                <button *repeat={LevelFilters}
                        layout="stretch content"
                        margin="0, 0, 0, 4"
                        padding="8, 4"
                        text={DisplayName}
                        opacity={Opacity}
                        click=|^SelectLevel(this)| />
                <scrollable *if={HasUseFilter} layout="stretch 150px" peeking="64">
                <lane orientation="vertical" layout="stretch content">
                    <label margin="0, 10, 0, 4"
                           font="dialogue"
                           color="#4a2c10"
                           text={UseFilterHeader} />
                    <button *repeat={UseFilters}
                            layout="stretch content"
                            margin="0, 0, 0, 3"
                            padding="8, 4"
                            text={DisplayName}
                            opacity={Opacity}
                            click=|^SelectUse(this)| />
                    <label margin="0, 6, 0, 3"
                           font="dialogue"
                           color="#4a2c10"
                           text={MinGradeHeader} />
                    <button *repeat={MinGradeFilters}
                            layout="stretch content"
                            margin="0, 0, 0, 3"
                            padding="8, 4"
                            text={DisplayName}
                            opacity={Opacity}
                            click=|^SelectMinGrade(this)| />
                    <label margin="0, 6, 0, 3"
                           font="dialogue"
                           color="#4a2c10"
                           text={EvaluationStatusHeader} />
                    <button *repeat={EvaluationStatusFilters}
                            layout="stretch content"
                            margin="0, 0, 0, 3"
                            padding="8, 4"
                            text={DisplayName}
                            opacity={Opacity}
                            click=|^SelectEvaluationStatus(this)| />
                    <label margin="0, 6, 0, 3"
                           font="dialogue"
                           color="#4a2c10"
                           text={UseSortHeader} />
                    <button *repeat={UseSortOptions}
                            layout="stretch content"
                            margin="0, 0, 0, 3"
                            padding="8, 4"
                            text={DisplayName}
                            opacity={Opacity}
                            click=|^SelectUseSort(this)| />
                </lane>
                </scrollable>
                <label margin="0, 10, 0, 4"
                       font="dialogue"
                       color="#4a2c10"
                       text={SettingsTitle} />
                <button layout="stretch content"
                        margin="0, 0, 0, 4"
                        padding="8, 4"
                        text={TooltipToggleLabel}
                        click=|^ToggleTooltips()| />
                <button layout="stretch content"
                        margin="0, 0, 0, 4"
                        padding="8, 4"
                        text={HintToggleLabel}
                        click=|^ToggleInspectHints()| />
                <button *if={CanOpenGeneBank}
                        layout="stretch content"
                        margin="0, 0, 0, 4"
                        padding="8, 4"
                        text={GeneBankEntryLabel}
                        click=|^OpenGeneBank()| />
                <label color="#5a3a1a"
                       scale="0.75"
                       layout="stretch content"
                       text={KeyHelpText} />
                <scrollable layout="stretch stretch" peeking="64" margin="0, 8, 0, 0">
                    <lane orientation="vertical" layout="stretch content">
                        <lane orientation="horizontal" vertical-content-alignment="middle" margin="0, 0, 0, 4">
                            <image sprite={@Mods/StardewGenetics.Base/Sprites/codex:notebook} layout="28px 28px" margin="0, 0, 6, 0" />
                            <label font="dialogue" color="#4a2c10" text={HelpTitle} />
                        </lane>
                        <label color="#5a3a1a" scale="0.78" layout="stretch content" margin="0, 0, 0, 4" text={HelpLine1} />
                        <label color="#5a3a1a" scale="0.78" layout="stretch content" margin="0, 0, 0, 4" text={HelpLine2} />
                        <label color="#5a3a1a" scale="0.78" layout="stretch content" margin="0, 0, 0, 4" text={HelpLine3} />
                        <label color="#5a3a1a" scale="0.78" layout="stretch content" margin="0, 0, 0, 4" text={HelpLine4} />
                        <lane orientation="horizontal" vertical-content-alignment="middle" margin="0, 12, 0, 4">
                            <image sprite={@Mods/StardewGenetics.Base/Sprites/codex:notebook} layout="28px 28px" margin="0, 0, 6, 0" />
                            <label font="dialogue" color="#4a2c10" text={ResearchOverviewTitle} />
                        </lane>
                        <label color="#7a4a21" scale="0.74" layout="stretch content" margin="0, 0, 0, 6" text={ResearchOverviewSettlement} />
                        <lane *repeat={ResearchOverviewGroups}
                              orientation="vertical"
                              layout="stretch content"
                              margin="0, 0, 0, 8">
                            <label font="dialogue" color="#6b3f19" scale="0.86" layout="stretch content" text={Title} />
                            <label *repeat={Lines}
                                   color="#4a2c10"
                                   scale="0.74"
                                   layout="stretch content"
                                   margin="6, 0, 0, 2"
                                   text={Text} />
                        </lane>
                    </lane>
                </scrollable>
            </lane>
            <lane orientation="vertical" layout="300px stretch" margin="0, 0, 12, 0">
                <lane orientation="horizontal" vertical-content-alignment="middle" margin="0, 0, 0, 6">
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
                       text={EntriesHeader} />
                <frame *if={HasEntries}
                       layout="stretch stretch"
                       padding="8"
                       background={@Mods/StardewUI/Sprites/ControlBorder}>
                    <scrollable layout="stretch stretch" peeking="128">
                        <lane orientation="vertical" layout="stretch content">
                            <button *repeat={Entries}
                                    layout="stretch content"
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
                           layout="stretch content"
                           horizontal-alignment="middle"
                           text={EmptyMessage} />
                </lane>
            </lane>
            <frame layout="stretch stretch"
                   padding="12"
                   background={@Mods/StardewUI/Sprites/ControlBorder}>
                <lane orientation="vertical" layout="stretch stretch">
                    <lane orientation="horizontal" vertical-content-alignment="middle" margin="0, 0, 0, 4">
                        <image sprite={@Mods/StardewGenetics.Base/Sprites/codex:sprout} layout="32px 32px" margin="0, 0, 8, 0" />
                        <label font="dialogue" color="#4a2c10" text={DetailHeader} />
                    </lane>
                    <lane orientation="horizontal" vertical-content-alignment="middle" margin="0, 0, 0, 4">
                        <label font="dialogue" color="#6b3f19" layout="stretch content" text={SelectedEntryTitle} />
                        <label color="#7a4a21" margin="8, 0, 0, 0" text={SelectedEntryStatusLabel} />
                    </lane>
                    <label color="#5a3a1a"
                           layout="stretch content"
                           margin="0, 0, 0, 8"
                           text={SelectedEntrySubtitle} />
                    <frame layout="stretch stretch"
                           padding="8"
                           background={@Mods/StardewUI/Sprites/ControlBorder}>
                        <scrollable layout="stretch stretch" peeking="128">
                            <lane orientation="vertical" layout="stretch content">
                                <lane *repeat={SelectedSections}
                                      orientation="vertical"
                                      layout="stretch content"
                                      margin="0, 0, 0, 10">
                                    <label font="dialogue"
                                           color="#6b3f19"
                                           layout="stretch content"
                                           text={Header} />
                                    <lane *repeat={Rows}
                                          orientation="vertical"
                                          layout="stretch content"
                                          margin="12, 0, 0, 4">
                                        <label color="#7a4a21"
                                               layout="stretch content"
                                               text={Label} />
                                        <label margin="8, 0, 0, 0"
                                               color="#4a2c10"
                                               layout="stretch content"
                                               text={Value} />
                                    </lane>
                                </lane>
                            </lane>
                        </scrollable>
                    </frame>
                    <lane orientation="vertical" margin="0, 8, 0, 0">
                        <label font="dialogue" color="#4a2c10" text={DifficultyHeader} />
                        <label color="#6b3f19" text={CurrentDifficultyName} />
                        <label color="#5a3a1a"
                               scale="0.8"
                               layout="stretch content"
                               text={CurrentDifficultyDescription} />
                        <lane orientation="horizontal" margin="0, 4, 0, 0">
                            <button *repeat={DifficultyOptions}
                                    layout="content content"
                                    margin="0, 0, 4, 4"
                                    padding="8, 4"
                                    text={DisplayName}
                                    opacity={Opacity}
                                    click=|^SelectDifficulty(this)| />
                        </lane>
                        <label color="#7a4a21"
                               scale="0.8"
                               layout="stretch content"
                               text={DifficultyNote} />
                        <label color="#5a3a1a"
                               scale="0.75"
                               layout="stretch content"
                               text={SyncStatusText} />
                    </lane>
                </lane>
            </frame>
        </lane>
    </frame>
</lane>
