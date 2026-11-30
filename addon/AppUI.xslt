<?xml version="1.0" encoding="utf-8"?>
<xsl:stylesheet version="1.0"
                xmlns:xsl="http://www.w3.org/1999/XSL/Transform"
                xmlns:frmwrk="Corel Framework Data">
  <xsl:output method="xml" encoding="utf-8" indent="yes"/>

  <!-- Identity transform -->
  <xsl:template match="node()|@*">
    <xsl:copy>
      <xsl:apply-templates select="node()|@*"/>
    </xsl:copy>
  </xsl:template>

  <!-- Register WPF Host control and Window > Dockers toggle command -->
  <xsl:template match="uiConfig/items">
    <xsl:copy>
      <xsl:apply-templates select="node()|@*"/>
      <xsl:if test="not(itemData[@guid='9a3e5c14-8b2f-4d71-9c63-1f8e2a4b6d02'])">
        <itemData guid="9a3e5c14-8b2f-4d71-9c63-1f8e2a4b6d02"
                  type="wpfhost"
                  hostedType="Addons\CorelExplorer\CorelExplorer.dll,CorelExplorer.DockerUI"
                  enable="true"/>
      </xsl:if>
      <xsl:if test="not(itemData[@guid='9a3e5c14-8b2f-4d71-9c63-1f8e2a4b6d03'])">
        <itemData guid="9a3e5c14-8b2f-4d71-9c63-1f8e2a4b6d03"
                  noBmpOnMenu="true"
                  type="checkButton"
                  check="*Docker('9a3e5c14-8b2f-4d71-9c63-1f8e2a4b6d01')"
                  enable="true"
                  userCaption="Explorador de Arquivos"
                  caption="Explorador de Arquivos"
                  nonLocalizableName="CorelExplorerDockerToggle"/>
      </xsl:if>
    </xsl:copy>
  </xsl:template>

  <!-- Register the native Docker panel -->
  <xsl:template match="uiConfig/dockers">
    <xsl:copy>
      <xsl:apply-templates select="node()|@*"/>
      <xsl:if test="not(dockerData[@guid='9a3e5c14-8b2f-4d71-9c63-1f8e2a4b6d01'])">
        <dockerData guid="9a3e5c14-8b2f-4d71-9c63-1f8e2a4b6d01"
                    userCaption="Explorador de Arquivos"
                    caption="Explorador de Arquivos"
                    nonLocalizableName="CorelExplorerDocker"
                    wantReturn="true"
                    noPadding="true">
          <container>
            <item dock="fill" margin="0,0,0,0" guidRef="9a3e5c14-8b2f-4d71-9c63-1f8e2a4b6d02"/>
          </container>
        </dockerData>
      </xsl:if>
    </xsl:copy>
  </xsl:template>

  <!-- Inject into Window > Dockers menu -->
  <xsl:template match="commandBarData[@guid='3eaa9bbe-28fd-4672-9128-02974ee96332']/menu">
    <xsl:copy>
      <xsl:apply-templates select="node()|@*"/>
      <xsl:if test="not(item[@guidRef='9a3e5c14-8b2f-4d71-9c63-1f8e2a4b6d03'])">
        <item guidRef="9a3e5c14-8b2f-4d71-9c63-1f8e2a4b6d03"/>
      </xsl:if>
    </xsl:copy>
  </xsl:template>
</xsl:stylesheet>
