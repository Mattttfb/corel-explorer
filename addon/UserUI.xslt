<?xml version="1.0" encoding="utf-8"?>
<xsl:stylesheet version="1.0"
                xmlns:xsl="http://www.w3.org/1999/XSL/Transform">
  <xsl:output method="xml" encoding="utf-8" indent="yes"/>

  <!-- Identity transform -->
  <xsl:template match="node()|@*">
    <xsl:copy>
      <xsl:apply-templates select="node()|@*"/>
    </xsl:copy>
  </xsl:template>

  <!-- Ensure Explorador de Arquivos appears in Window > Dockers in customized user workspaces -->
  <xsl:template match="commandBarData[@guid='3eaa9bbe-28fd-4672-9128-02974ee96332']/menu">
    <xsl:copy>
      <xsl:apply-templates select="node()|@*"/>
      <xsl:if test="not(item[@guidRef='9a3e5c14-8b2f-4d71-9c63-1f8e2a4b6d03'])">
        <item guidRef="9a3e5c14-8b2f-4d71-9c63-1f8e2a4b6d03"/>
      </xsl:if>
    </xsl:copy>
  </xsl:template>
</xsl:stylesheet>
