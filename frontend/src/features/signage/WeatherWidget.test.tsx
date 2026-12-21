import { render, screen, within } from '@testing-library/react';
import { describe, expect, it } from 'vitest';
import type { SignageWeather } from '../../shared/api/client';
import { WeatherWidget } from './WeatherWidget';

describe('WeatherWidget', () => {
  it('renders core description and temperature without details', () => {
    render(<WeatherWidget weather={{ description: 'Parçalı bulutlu', temperatureC: 13 }} />);

    const widget = screen.getByRole('group', { name: 'Hava durumu' });
    expect(widget).toHaveTextContent('Parçalı bulutlu · 13°C');
    expect(within(widget).queryByRole('list')).not.toBeInTheDocument();
  });

  it('renders selected detail lines in given order', () => {
    const weather: SignageWeather = {
      description: 'Parçalı bulutlu',
      temperatureC: 13,
      details: [
        { key: 'feels-like', label: 'Hissedilen', value: '15°C' },
        { key: 'humidity', label: 'Nem', value: '%48' },
        { key: 'wind-speed', label: 'Rüzgâr', value: '12 km/sa' },
        { key: 'wind-direction', label: 'Rüzgâr yönü', value: 'KB' },
        { key: 'precipitation', label: 'Yağış', value: '0,5 mm' }
      ]
    };

    render(<WeatherWidget weather={weather} />);

    const widget = screen.getByRole('group', { name: 'Hava durumu' });
    expect(widget).toHaveTextContent('Parçalı bulutlu · 13°C');
    const items = within(widget).getAllByRole('listitem');
    expect(items.map((item) => item.textContent)).toEqual([
      'Hissedilen: 15°C',
      'Nem: %48',
      'Rüzgâr: 12 km/sa',
      'Rüzgâr yönü: KB',
      'Yağış: 0,5 mm'
    ]);
  });

  it('renders only the details present in the payload', () => {
    render(
      <WeatherWidget
        weather={{
          description: 'Açık',
          temperatureC: 20,
          details: [
            { key: 'humidity', label: 'Nem', value: '%40' },
            { key: 'wind-direction', label: 'Rüzgâr yönü', value: 'D' }
          ]
        }}
      />
    );

    const items = screen.getAllByRole('listitem');
    expect(items.map((item) => item.textContent)).toEqual(['Nem: %40', 'Rüzgâr yönü: D']);
  });

  it('renders nothing without weather data', () => {
    const { container } = render(<WeatherWidget weather={null} />);

    expect(container).toBeEmptyDOMElement();
    expect(screen.queryByRole('group', { name: 'Hava durumu' })).not.toBeInTheDocument();
  });
});
