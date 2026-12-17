import { SimpleGrid } from "@mantine/core";
import { Badge, MetricTile, SpotlightCard } from "@teelur/budget-board-ui";
import React from "react";
import type { AnnualRecapStoryMetric } from "~/helpers/annualRecapPresentation";

interface AnnualRecapStoryCardProps {
  title: string;
  description: string;
  metrics: AnnualRecapStoryMetric[];
  award?: string;
  children?: React.ReactNode;
}

const AnnualRecapStoryCard = ({
  title,
  description,
  metrics,
  award,
  children,
}: AnnualRecapStoryCardProps): React.ReactNode => (
  <SpotlightCard title={title} description={description}>
    {award && (
      <Badge color="primary" size="sm" variant="light">
        {award}
      </Badge>
    )}
    {children}
    {metrics.length > 0 && (
      <SimpleGrid cols={{ base: 1, sm: 2 }} spacing="md">
        {metrics.map((metric) => (
          <MetricTile
            key={metric.label}
            label={metric.label}
            value={metric.value}
            detail={metric.detail}
            variant="inverse"
          />
        ))}
      </SimpleGrid>
    )}
  </SpotlightCard>
);

export default AnnualRecapStoryCard;
