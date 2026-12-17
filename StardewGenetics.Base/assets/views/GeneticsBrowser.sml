<lane orientation="vertical" horizontal-content-alignment="middle">
    <banner background={@Mods/StardewUI/Sprites/BannerBackground}
            background-border-thickness="48, 0"
            padding="12"
            text={Title} />
    <label margin="0, 8, 0, 0"
           color="#4a2c10"
           text={Subtitle}
           horizontal-alignment="middle" />
    <frame layout="80%[640..1120] 76%[400..720]"
           margin="0, 12, 0, 0"
           padding="24"
           background={@Mods/StardewUI/Sprites/ControlBorder}>
        <lane *if={HasSpecies} layout="stretch stretch" orientation="horizontal">
            <lane layout="240px stretch" margin="0, 0, 16, 0" orientation="vertical">
                <label margin="0, 0, 0, 8"
                       font="dialogue"
                       color="#4a2c10"
                       text={SpeciesHeader} />
                <scrollable layout="stretch stretch" peeking="64">
                    <lane orientation="vertical" layout="stretch content">
                        <button *repeat={Species}
                                layout="stretch content"
                                margin="0, 0, 0, 6"
                                padding="8, 4"
                                text={DisplayName}
                                tooltip={Id}
                                click=|^SelectSpecies(Id)| />
                    </lane>
                </scrollable>
            </lane>
            <frame layout="stretch stretch"
                   padding="12"
                   background={@Mods/StardewUI/Sprites/ControlBorder}>
                <scrollable layout="stretch stretch" peeking="160">
                    <lane orientation="vertical" layout="stretch content">
                        <label margin="0, 0, 0, 4"
                               font="dialogue"
                               color="#4a2c10"
                               layout="stretch content"
                               text={SelectedSpeciesName} />
                        <label margin="0, 0, 0, 12"
                               color="#5a3a1a"
                               layout="stretch content"
                               text={SelectedSpeciesId} />
                        <lane *repeat={SelectedSections}
                              orientation="vertical"
                              layout="stretch content"
                              margin="0, 0, 0, 12">
                            <label margin="0, 0, 0, 4"
                                   font="dialogue"
                                   color="#6b3f19"
                                   layout="stretch content"
                                   text={Header} />
                            <lane *repeat={Rows}
                                  orientation="vertical"
                                  layout="stretch content"
                                  margin="16, 0, 0, 6">
                                <label color="#7a4a21"
                                       layout="stretch content"
                                       text={Label} />
                                <label margin="12, 0, 0, 0"
                                       layout="stretch content"
                                       text={Value} />
                            </lane>
                        </lane>
                    </lane>
                </scrollable>
            </frame>
        </lane>
        <lane *if={IsEmpty}
              layout="stretch stretch"
              orientation="vertical"
              horizontal-content-alignment="middle"
              vertical-content-alignment="middle">
            <label font="dialogue"
                   color="#4a2c10"
                   horizontal-alignment="middle"
                   layout="stretch content"
                   text={EmptyMessage} />
        </lane>
    </frame>
    <label margin="0, 8, 0, 0"
           color="#5a3a1a"
           scale="0.75"
           horizontal-alignment="middle"
           text={FingerprintText} />
</lane>
