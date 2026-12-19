<frame layout="80%[560..1120] 82%[320..780]"
       padding="20"
       background={@Mods/StardewUI/Sprites/ControlBorder}>
    <lane orientation="vertical" layout="stretch stretch" horizontal-content-alignment="middle">
        <banner background={@Mods/StardewUI/Sprites/BannerBackground}
                background-border-thickness="48, 0"
                padding="12"
                text={Title} />
        <label margin="0, 8, 0, 0"
               color="#4a2c10"
               text={Subtitle}
               horizontal-alignment="middle" />
        <lane *if={HasSpecies} layout="stretch stretch" orientation="horizontal" margin="0, 10, 0, 0">
            <lane layout="22%[150..240] stretch" margin="0, 0, 10, 0" orientation="vertical">
                <label margin="0, 0, 0, 8"
                       font="dialogue"
                       color="#4a2c10"
                       layout="100% content"
                       text={SpeciesHeader} />
                <scrollable layout="stretch stretch" peeking="64" scrollbar-margin="-48, 0, 0, 0">
                    <lane orientation="vertical" layout="stretch content" padding="0, 0, 48, 0">
                        <button *repeat={Species}
                                layout="100% content"
                                margin="0, 0, 0, 6"
                                padding="8, 4"
                                text={DisplayName}
                                tooltip={Id}
                                click=|^SelectSpecies(Id)| />
                    </lane>
                </scrollable>
            </lane>
            <frame layout="stretch stretch"
                   padding="12, 12, 56, 12"
                   background={@Mods/StardewUI/Sprites/ControlBorder}>
                <scrollable layout="stretch stretch" peeking="160" scrollbar-margin="4, 0, 0, 0">
                    <lane orientation="vertical" layout="stretch content">
                        <label margin="0, 0, 0, 4"
                               font="dialogue"
                               color="#4a2c10"
                               layout="100% content"
                               text={SelectedSpeciesName} />
                        <label margin="0, 0, 0, 12"
                               color="#5a3a1a"
                               layout="100% content"
                               text={SelectedSpeciesId} />
                        <lane *repeat={SelectedSections}
                              orientation="vertical"
                              layout="100% content"
                              margin="0, 0, 0, 12">
                            <label margin="0, 0, 0, 4"
                                   font="dialogue"
                                   color="#6b3f19"
                                   layout="100% content"
                                   text={Header} />
                            <lane *repeat={Rows}
                                  orientation="vertical"
                                  layout="100% content"
                                  margin="16, 0, 0, 6">
                                <label color="#7a4a21"
                                       layout="100% content"
                                       text={Label} />
                                <label margin="12, 0, 0, 0"
                                       layout="100% content"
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
                   layout="100% content"
                   text={EmptyMessage} />
        </lane>
        <label margin="0, 8, 0, 0"
               color="#5a3a1a"
               scale="0.75"
               horizontal-alignment="middle"
               layout="100% content"
               text={FingerprintText} />
    </lane>
</frame>
